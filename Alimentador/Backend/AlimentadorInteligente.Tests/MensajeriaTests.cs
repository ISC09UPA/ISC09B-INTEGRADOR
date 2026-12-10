using AlimentadorInteligente.Application;
using AlimentadorInteligente.Application.Abstractions;
using AlimentadorInteligente.Infrastructure;
using AlimentadorInteligente.Infrastructure.Mensajeria;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AlimentadorInteligente.Tests;

/// <summary>
/// Comprueba el cableado de la cola de alertas: sin configuración todo se despacha en el proceso y no se
/// arranca el consumidor; con Service Bus se cambia el publicador y se registra el BackgroundService.
/// </summary>
public class MensajeriaTests
{
    private static ServiceProvider Proveedor(params (string Clave, string Valor)[] ajustes)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(ajustes.ToDictionary(a => a.Clave, a => (string?)a.Valor))
            .Build();

        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AddApplication();
        servicios.AddInfrastructure(config);
        return servicios.BuildServiceProvider();
    }

    [Fact]
    public async Task Sin_Service_Bus_se_despacha_en_el_proceso()
    {
        // DisposeAsync: ServiceBusProcessor (cuando lo hay) solo se libera así
        await using var proveedor = Proveedor();

        using var scope = proveedor.CreateScope();
        Assert.IsType<ColaAlertasEnProceso>(scope.ServiceProvider.GetRequiredService<IColaAlertas>());
        Assert.DoesNotContain(proveedor.GetServices<IHostedService>(), servicio => servicio is ProcesadorAlertasJob);
    }

    [Fact]
    public async Task Con_Service_Bus_se_publica_en_la_cola_y_se_consume()
    {
        await using var proveedor = Proveedor((
            "ServiceBus:ConnectionString",
            "Endpoint=sb://prueba.servicebus.windows.net/;SharedAccessKeyName=prueba;SharedAccessKey=YWJjZGVmZ2g="));

        using var scope = proveedor.CreateScope();
        Assert.IsType<ColaAlertasServiceBus>(scope.ServiceProvider.GetRequiredService<IColaAlertas>());
        Assert.Contains(proveedor.GetServices<IHostedService>(), servicio => servicio is ProcesadorAlertasJob);
    }
}
