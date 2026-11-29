using System.IdentityModel.Tokens.Jwt;
using System.Text;
using System.Text.Json.Serialization;
using AlimentadorInteligente.API.Auth;
using AlimentadorInteligente.API.Filters;
using AlimentadorInteligente.API.Hubs;
using AlimentadorInteligente.API.Middleware;
using AlimentadorInteligente.Application;
using AlimentadorInteligente.Application.Abstractions;
using AlimentadorInteligente.Infrastructure;
using AlimentadorInteligente.Infrastructure.Options;
using AlimentadorInteligente.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IUsuarioActual, UsuarioActual>();
builder.Services.AddSingleton<INotificadorTiempoReal, NotificadorSignalR>();

builder.Services
    .AddControllers(o => o.Filters.Add<ValidacionFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSignalR()
    .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Los 401 y 403 de la autorización llegan sin cuerpo; UseStatusCodePages les da el mismo formato que a los demás errores
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
{
    if (c.ProblemDetails.Status == StatusCodes.Status401Unauthorized)
    {
        c.ProblemDetails.Title = "No autorizado";
        c.ProblemDetails.Detail ??= "Inicia sesión para continuar.";
    }
    else if (c.ProblemDetails.Status == StatusCodes.Status403Forbidden)
    {
        c.ProblemDetails.Title = "Acceso denegado";
        c.ProblemDetails.Detail ??= "No tienes permiso para esta acción.";
    }
});
builder.Services.AddExceptionHandler<ManejadorErrores>();
builder.Services.AddOpenApi();
// /health solo dice si la API responde (la Pi y el App Service lo usan); /health/db además prueba PostgreSQL
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("postgres", tags: ["db"]);

// CORS solo para pruebas desde el navegador; la app nativa no lo necesita
var origenes = builder.Configuration.GetSection("Cors:Origenes").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.WithOrigins(origenes).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

// --- Autenticación: JWT para la app, clave de dispositivo para la Raspberry Pi ---
var jwt = builder.Configuration.GetSection(JwtOptions.Seccion).Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
    throw new InvalidOperationException(
        "Falta Jwt:Key (mínimo 32 caracteres). Configúrala con: dotnet user-secrets set \"Jwt:Key\" \"<clave>\"");

JwtSecurityTokenHandler.DefaultMapInboundClaims = false;
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        // SignalR manda el token en el query string al abrir el WebSocket
        o.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                    context.Token = token;
                return Task.CompletedTask;
            }
        };
    })
    .AddScheme<AuthenticationSchemeOptions, DeviceKeyAuthenticationHandler>(DeviceKeyAuthenticationHandler.Esquema, null);
// Administración: el rol se consulta en la BD en cada petición, no se guarda en el JWT
builder.Services.AddScoped<IAuthorizationHandler, AdministradorAuthorizationHandler>();
builder.Services.AddAuthorization(o => o.AddPolicy(RequisitoAdministrador.Politica, p => p
    .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
    .RequireAuthenticatedUser()
    .AddRequirements(new RequisitoAdministrador())));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

// En producción, la documentación se publica solo con OpenApi__Publica=true (no expone datos, solo el contrato)
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Publica"))
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<AlimentadorHub>("/hubs/alimentador");
// La Raspberry Pi lo consulta cada 15 s para saber si hay internet (sección 8.3)
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = c => !c.Tags.Contains("db") });
app.MapHealthChecks("/health/db");

app.Run();

public partial class Program;   // para pruebas de integración
