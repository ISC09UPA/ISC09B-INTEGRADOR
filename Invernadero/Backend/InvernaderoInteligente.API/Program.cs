using System.Text;
using Azure.Messaging.ServiceBus;
using InvernaderoInteligente.Application.Interfaces;
using InvernaderoInteligente.Infrastructure;
using InvernaderoInteligente.Infrastructure.ExternalServices;
using InvernaderoInteligente.Infrastructure.Persistence;
using InvernaderoInteligente.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using NSwag.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddCors(options =>
{
    options.AddPolicy("PermitirTodo", policy =>
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod());
});

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddScoped<IAuthService, AuthService>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(builder.Configuration["Jwt:SecretKey"]!))
        };
    });

builder.Services.AddAuthorization(options =>
{
    // Protección por defecto: cualquier endpoint (actual o futuro) exige un
    // usuario autenticado, salvo que se marque explícitamente [AllowAnonymous].
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});
builder.Services.AddImageClassification(builder.Configuration);
builder.Services.Configure<ServiceBusSettings>(builder.Configuration.GetSection("ServiceBus"));
builder.Services.Configure<MachineLearningSettings>(builder.Configuration.GetSection("MachineLearning"));
builder.Services.AddHttpClient<IMachinLearningService, MachinLearningService>();
builder.Services.AddScoped<IProcesarLecturasService, ProcesarLecturasService>();

builder.Services.AddScoped<IPrediccionRiegoRepository, PrediccionRiegoRepository>();
builder.Services.AddScoped<ILecturaRepository, LecturaRepository>();
builder.Services.AddScoped<IClasificacionImagenRepository, ClasificacionImagenRepository>();
builder.Services.AddScoped<IRiegoRepository, RiegoRepository>();
builder.Services.AddScoped<IWateringService, WateringService>();
builder.Services.AddScoped<IActuadoresService, ActuadoresService>();
builder.Services.AddSingleton<LatestImageClassificationStore>();

var bus = builder.Configuration.GetSection("ServiceBus").Get<ServiceBusSettings>() ?? new ServiceBusSettings();
if (!string.IsNullOrWhiteSpace(bus.LecturasConnectionString))
{
    builder.Services.AddKeyedSingleton("lecturas", (_, _) => new ServiceBusClient(bus.LecturasConnectionString));
    builder.Services.AddHostedService<LecturasWorker>();
}
if (!string.IsNullOrWhiteSpace(bus.ComandosConnectionString))
{
    builder.Services.AddKeyedSingleton("comandos", (_, _) => new ServiceBusClient(bus.ComandosConnectionString));
    builder.Services.AddSingleton<IBusServices, BusService>();
}
else
{
    builder.Services.AddSingleton<IBusServices, NullBusService>();
}

if (!string.IsNullOrWhiteSpace(builder.Configuration["AzureBlob:ConnectionString"]))
{
    builder.Services.AddHostedService<LatestImageClassificationWorker>();
}

var app = builder.Build();

// Crea las tablas nuevas (Clasificaciones, Predicciones, EventosRiego,
// ConfiguracionRiego) si no existen en la BD Azure. Idempotente.
try
{
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await DbInitializer.EnsureTablasNuevasAsync(db);
        await DbInitializer.EnsureDatosSemillaAsync(db);
        await DbInitializer.EnsureSensoresAsync(db);
    }
}
catch (Exception ex)
{
    var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");
    logger.LogError(ex, "No se pudieron crear las tablas nuevas en la base de datos.");
}

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUi(settings =>
    {
        settings.SwaggerRoutes.Add(new SwaggerUiRoute("Invernadero API", "/openapi/v1.json"));
    });
}
app.UseHttpsRedirection();

app.UseCors("PermitirTodo");

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();


