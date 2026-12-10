using AlimentadorInteligente.Application;
using AlimentadorInteligente.Application.Abstractions;
using AlimentadorInteligente.Infrastructure.BackgroundJobs;
using AlimentadorInteligente.Infrastructure.IA;
using AlimentadorInteligente.Infrastructure.Mapas;
using AlimentadorInteligente.Infrastructure.Mensajeria;
using AlimentadorInteligente.Infrastructure.Notifications;
using AlimentadorInteligente.Infrastructure.Options;
using AlimentadorInteligente.Infrastructure.Persistence;
using AlimentadorInteligente.Infrastructure.Security;
using AlimentadorInteligente.Infrastructure.Storage;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlimentadorInteligente.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<JwtOptions>(config.GetSection(JwtOptions.Seccion));
        services.Configure<BlobStorageOptions>(config.GetSection(BlobStorageOptions.Seccion));
        services.Configure<ExpoPushOptions>(config.GetSection(ExpoPushOptions.Seccion));
        services.AddSingleton(config.GetSection(AdminOpciones.Seccion).Get<AdminOpciones>() ?? new AdminOpciones());

        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(config.GetConnectionString("Postgres")));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ITokenService, TokenService>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();

        // Sin esta configuración solo fallan las fotos y OTA, no el resto de los endpoints de la Pi.
        // Prioridad: cadena con llave (Azurite) → endpoint con identidad administrada (Azure) → Azurite local.
        var blob = config.GetSection(BlobStorageOptions.Seccion).Get<BlobStorageOptions>() ?? new BlobStorageOptions();
        services.AddSingleton(_ =>
            !string.IsNullOrWhiteSpace(blob.ConnectionString) ? new BlobServiceClient(blob.ConnectionString)
            : !string.IsNullOrWhiteSpace(blob.ServiceUri) ? new BlobServiceClient(new Uri(blob.ServiceUri), new DefaultAzureCredential())
            : new BlobServiceClient("UseDevelopmentStorage=true"));
        services.AddSingleton<IAlmacenamientoArchivos, BlobStorageService>();

        services.AddHttpClient<IPushService, ExpoPushService>();

        // Una sola instancia del correo: AzureEmailService envía y AlertaService decide con los tipos
        // importantes a través de su clase base NotificacionEmailOpciones
        var email = config.GetSection(EmailOptions.Seccion).Get<EmailOptions>() ?? new EmailOptions();
        services.AddSingleton(email);
        services.AddSingleton<NotificacionEmailOpciones>(email);
        services.AddSingleton<IEmailService, AzureEmailService>();

        // Azure Maps: la búsqueda de POIs por categoría solo existe en la Search API v1, así que queda
        // aislada detrás de estas interfaces para poder reemplazarla
        services.Configure<AzureMapsOptions>(config.GetSection(AzureMapsOptions.Seccion));
        services.AddMemoryCache();
        services.AddHttpClient<IBuscadorTiendas, AzureMapsService>();
        services.AddHttpClient<ICredencialMapa, AzureMapsService>();

        // Azure OpenAI con visión: sin Endpoint y Deployment el endpoint de identificaciones responde 503
        services.Configure<AzureOpenAIOptions>(config.GetSection(AzureOpenAIOptions.Seccion));
        services.AddSingleton<IIdentificadorMascotas, AzureOpenAIIdentificador>();

        // Cola de alertas (Azure Service Bus). Sin configuración se despacha en el mismo proceso, así
        // desarrollo y pruebas siguen funcionando sin el recurso
        services.Configure<ServiceBusOptions>(config.GetSection(ServiceBusOptions.Seccion));
        var bus = config.GetSection(ServiceBusOptions.Seccion).Get<ServiceBusOptions>() ?? new ServiceBusOptions();
        var cola = string.IsNullOrWhiteSpace(bus.Cola) ? "alertas" : bus.Cola;
        services.AddSingleton<ColaAlertasEnProceso>();
        if (!string.IsNullOrWhiteSpace(bus.ConnectionString) || !string.IsNullOrWhiteSpace(bus.FullyQualifiedNamespace))
        {
            services.AddSingleton(_ =>
                !string.IsNullOrWhiteSpace(bus.ConnectionString) ? new ServiceBusClient(bus.ConnectionString)
                : new ServiceBusClient(bus.FullyQualifiedNamespace, new DefaultAzureCredential()));
            services.AddSingleton(sp => sp.GetRequiredService<ServiceBusClient>().CreateSender(cola));
            services.AddSingleton(sp => sp.GetRequiredService<ServiceBusClient>().CreateProcessor(cola,
                new ServiceBusProcessorOptions { AutoCompleteMessages = false, MaxConcurrentCalls = 4 }));
            services.AddSingleton<IColaAlertas, ColaAlertasServiceBus>();
            services.AddHostedService<ProcesadorAlertasJob>();
        }
        else
        {
            services.AddSingleton<IColaAlertas>(sp => sp.GetRequiredService<ColaAlertasEnProceso>());
        }

        services.AddHostedService<MonitorConexionJob>();
        services.AddHostedService<DeteccionAnomaliasJob>();
        services.AddHostedService<AjusteNocturnoJob>();
        return services;
    }
}
