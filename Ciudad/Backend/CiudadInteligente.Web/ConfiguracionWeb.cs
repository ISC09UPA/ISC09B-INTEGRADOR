using System.Reflection;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Infrastructure;
using CiudadInteligente.Infrastructure.Configuracion;
using CiudadInteligente.Web.Endpoints;
using CiudadInteligente.Web.Seguridad;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace CiudadInteligente.Web;

// Configuración común de los microservicios. Cada Program.cs solo dice qué módulos expone:
//   builder.AgregarCruceInteligente(ModuloServicio.Alertas, "alertas");
//   var app = builder.Build();
//   await app.UsarCruceInteligenteAsync();
public static class ConfiguracionWeb
{
    public static WebApplicationBuilder AgregarCruceInteligente(this WebApplicationBuilder builder, ModuloServicio modulos, string nombreServicio)
    {
        var services = builder.Services;
        var config = builder.Configuration;
        var esDesarrollo = builder.Environment.IsDevelopment();

        services.AddSingleton(new InfoServicio(nombreServicio, modulos));

        // ---- Negocio + infraestructura (local o Azure según variables de entorno) ----
        services.AddCiudadInteligente(config, new OpcionesHost
        {
            NombreServicio = nombreServicio,
            ConsumirAlertas = modulos.HasFlag(ModuloServicio.Alertas),
            // la cola de telemetría la procesa la Function App; un App Service solo si se pide explícitamente
            ConsumirTelemetria = config.GetValue("Telemetria:ConsumirCola", false),
            CarpetaUploads = Path.Combine(builder.Environment.ContentRootPath, "wwwroot", "uploads")
        });

        // ---- JSON: enums como texto ("NorteSur" en vez de 1) ----
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        // ---- Seguridad: JWT con roles ----
        var jwt = OpcionesJwt.Desde(config, esDesarrollo);
        services.AddSingleton(jwt);
        services.AddSingleton<IGeneradorToken, GeneradorTokenJwt>();
        services.AddSingleton(OpcionesDispositivo.Desde(config, esDesarrollo));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;          // conserva "sub", "role", "name"
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Emisor,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audiencia,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = jwt.LlaveFirma,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = Claims.Nombre,
                    RoleClaimType = Claims.Rol
                };
            });
        services.AddAuthorization(o => o.AddPolicy(Claims.PoliticaAdmin, p => p.RequireRole("admin")));

        // ---- Límite de peticiones (fuerza bruta en login, abuso de subida de fotos) ----
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "anonimo",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
            o.AddPolicy("fotos", ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.User.FindFirst(Claims.UsuarioId)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "anonimo",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
        });

        // ---- CORS (la app nativa no lo necesita; sí la versión web de Expo) ----
        var origenes = config.GetSection("Cors:Origenes").Get<string[]>() ?? Array.Empty<string>();
        services.AddCors(o => o.AddPolicy("app", p =>
        {
            if (origenes.Length > 0) p.WithOrigins(origenes);
            else p.AllowAnyOrigin();
            p.AllowAnyMethod().AllowAnyHeader();
        }));

        // App Service pone un proxy delante: así se conoce la IP real del cliente (para el límite de peticiones)
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.KnownProxies.Clear();
        });

        // ---- Documentación (Swagger) ----
        services.AddOpenApi();
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen();

        // ---- Errores: respuesta JSON sin detalles internos ----
        services.AddProblemDetails();

        return builder;
    }

    public static async Task<WebApplication> UsarCruceInteligenteAsync(this WebApplication app)
    {
        var info = app.Services.GetRequiredService<InfoServicio>();
        var azure = app.Services.GetRequiredService<ConfiguracionAzure>();
        var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("CruceSmart");

        log.LogInformation("Servicio '{Servicio}' con módulos {Modulos}. Conexiones: {@Azure}", info.Nombre, info.Modulos, azure.Resumen());
        if (app.Services.GetRequiredService<OpcionesJwt>().UsaClaveDesarrollo)
            log.LogWarning("Usando la clave JWT de desarrollo. En Azure configura JWT_KEY.");

        // Crea tablas y datos iniciales (lo hace el servicio de usuarios, o el host local)
        if (info.Modulos.HasFlag(ModuloServicio.Usuarios) || app.Configuration.GetValue("BaseDatos:Inicializar", false))
            await app.Services.InicializarBaseDatosAsync(app.Configuration);

        app.UseForwardedHeaders();
        app.UseExceptionHandler(errores => errores.Run(ManejarErrorAsync));

        if (!app.Environment.IsDevelopment()) app.UseHsts();

        // Encabezados de seguridad básicos
        app.Use(async (ctx, next) =>
        {
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["X-Frame-Options"] = "DENY";
            ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
            await next();
        });

        if (app.Environment.IsDevelopment() || app.Configuration.GetValue("Swagger:Habilitado", false))
        {
            app.MapOpenApi();
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        app.UseCors("app");

        // Fotos guardadas en local (cuando no hay Blob Storage)
        if (!azure.UsaBlob)
        {
            var carpeta = Path.Combine(app.Environment.ContentRootPath, "wwwroot", "uploads");
            Directory.CreateDirectory(carpeta);
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(carpeta),
                RequestPath = "/uploads"
            });
        }

        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();

        // ---- Endpoints ----
        app.MapSaludEndpoints();
        if (info.Modulos.HasFlag(ModuloServicio.Usuarios)) app.MapUsuariosEndpoints();
        if (info.Modulos.HasFlag(ModuloServicio.Telemetria)) app.MapTelemetriaEndpoints();
        if (info.Modulos.HasFlag(ModuloServicio.Alertas)) app.MapAlertasEndpoints();

        return app;
    }

    private static void MapSaludEndpoints(this Microsoft.AspNetCore.Routing.IEndpointRouteBuilder app)
    {
        // GET /salud  (para App Service "Comprobación de estado" y para mantener despierto el servicio)
        app.MapGet("/salud", async (InfoServicio info, ConfiguracionAzure azure, IUnidadDeTrabajo uow) =>
        {
            var baseDatos = await uow.PuedeConectarAsync();

            return Results.Ok(new
            {
                servicio = info.Nombre,
                modulos = info.Modulos.ToString(),
                version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "1.0",
                baseDatos = baseDatos ? "ok" : "sin conexión",
                conexiones = azure.Resumen(),
                iotHubUltimoEnvio = CiudadInteligente.Infrastructure.Servicios.Azure.EnviadorComandosIoTHub.UltimoEnvio,
                iotHubUltimoError = CiudadInteligente.Infrastructure.Servicios.Azure.EnviadorComandosIoTHub.UltimoError,
                horaServidorUtc = DateTime.UtcNow
            });
        }).WithTags("Salud").AllowAnonymous();
    }

    // Errores no controlados -> JSON. Los ArgumentException son errores de validación (400).
    private static async Task ManejarErrorAsync(HttpContext ctx)
    {
        var error = ctx.Features.Get<IExceptionHandlerFeature>()?.Error;
        var log = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Errores");

        int codigo;
        string mensaje;
        switch (error)
        {
            case ArgumentException ae:
                codigo = StatusCodes.Status400BadRequest;
                mensaje = ae.Message;
                break;
            case BadHttpRequestException bad:
                codigo = bad.StatusCode;
                mensaje = "Petición inválida";
                break;
            case not null when error.GetType().Name == "DbUpdateException":
                log.LogError(error, "Error de base de datos");
                codigo = StatusCodes.Status409Conflict;
                mensaje = "No se pudo guardar el cambio. Intenta de nuevo.";
                break;
            default:
                log.LogError(error, "Error no controlado en {Ruta}", ctx.Request.Path);
                codigo = StatusCodes.Status500InternalServerError;
                mensaje = "Ocurrió un error en el servidor";
                break;
        }

        ctx.Response.StatusCode = codigo;
        await ctx.Response.WriteAsJsonAsync(new { mensaje });
    }
}

public record InfoServicio(string Nombre, ModuloServicio Modulos);
