using CiudadInteligente.Infrastructure;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

// Function App ciudad-inteligente-telemetria (modelo isolated worker).
// Usa exactamente la misma lógica que el host local (TelemetriaService), así que lo que
// funciona en local funciona igual aquí.
var host = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .ConfigureServices((contexto, services) =>
    {
        services.AddApplicationInsightsTelemetryWorkerService();
        services.ConfigureFunctionsApplicationInsights();

        services.AddCiudadInteligente(contexto.Configuration, new OpcionesHost
        {
            NombreServicio = "telemetria",
            ConsumirTelemetria = false,   // la cola la lee el trigger de la función, no un BackgroundService
            ConsumirAlertas = false       // las notificaciones las manda el microservicio de alertas
        });
    })
    .Build();

host.Run();
