using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ProyectoInteligente.Application.Common.Interfaces;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Infrastructure.Auth;
using ProyectoInteligente.Infrastructure.Hubs;
using ProyectoInteligente.Infrastructure.Options;
using ProyectoInteligente.Infrastructure.Persistence;
using ProyectoInteligente.Infrastructure.Services;

var builder = WebApplication.CreateBuilder(args);

var visionOptions = builder.Configuration.GetSection("AzureVision").Get<AzureVisionOptions>() ?? new AzureVisionOptions();
var openAiOptions = builder.Configuration.GetSection("AzureOpenAI").Get<AzureOpenAIOptions>() ?? new AzureOpenAIOptions();
var blobOptions = builder.Configuration.GetSection("AzureBlob").Get<AzureBlobOptions>() ?? new AzureBlobOptions();
var emailOptions = builder.Configuration.GetSection("AzureEmail").Get<AzureEmailOptions>() ?? new AzureEmailOptions();
var busOptions = builder.Configuration.GetSection("AzureServiceBus").Get<AzureServiceBusOptions>() ?? new AzureServiceBusOptions();

builder.Services.AddControllers().AddJsonOptions(o =>
{
    o.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSignalR();

builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(
    builder.Configuration.GetConnectionString("DefaultConnection"),
    sql => sql.EnableRetryOnFailure()));
builder.Services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

builder.Services.AddScoped<ITokenService, JwtTokenService>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!)),
        RoleClaimType = "role",
        NameClaimType = "name"
    };
    // WebSockets can't send an Authorization header, so the hub takes the token from the query string
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = ctx =>
        {
            var token = ctx.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                ctx.Token = token;
            return Task.CompletedTask;
        }
    };
});
builder.Services.AddAuthorization();

// Azure Vision + Azure OpenAI (from feature/computer-vision-api)
builder.Services.AddHttpClient();
builder.Services.AddSingleton(visionOptions);
builder.Services.AddSingleton(openAiOptions);
builder.Services.AddSingleton<IPeopleCounterService, AzureVisionPeopleCounterService>();
builder.Services.AddSingleton<IAzureOpenAIService, AzureOpenAIService>();
builder.Services.AddSingleton<IIntegracionService, IntegracionService>();

builder.Services.AddSingleton(blobOptions);
builder.Services.AddSingleton(emailOptions);
builder.Services.AddSingleton<IBlobStorageService, AzureBlobStorageService>();
builder.Services.AddSingleton<IEmailService, AzureEmailService>();
builder.Services.AddSingleton<IEmailTokenService, EmailTokenService>();

// Service Bus: the API publishes events, a background consumer processes them
builder.Services.AddSingleton(busOptions);
builder.Services.AddSingleton<IEventPublisher, AzureServiceBusPublisher>();
builder.Services.AddHostedService<EventConsumer>();
builder.Services.AddScoped<IOcupacionService, OcupacionService>();

builder.Services.AddCors(o => o.AddPolicy("AllowAll", p => p.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        await DbSeeder.RunAsync(db);
    }
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowAll");
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<ClinicHub>("/hubs/clinic");
app.Run();
