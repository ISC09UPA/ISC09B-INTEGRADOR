using System.Text;
using Azure.Messaging.ServiceBus;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Infrastructure.Configuracion;

namespace CiudadInteligente.Infrastructure.Servicios.Azure;

// AZURE: Service Bus (espacio de nombres ciudad-inteligente-bus-cola).
//  - cola "telemetria": la llena IoT Hub (ruta de mensajes); por HTTP también se puede encolar aquí.
//  - cola "alertas": avisa al microservicio de alertas que hay una notificación que mandar.
// Se activa con SERVICEBUS_CONNECTION_STRING (directiva con permisos Enviar y Escuchar, NO RootManageSharedAccessKey).
public sealed class ClienteServiceBus : IAsyncDisposable
{
    public ServiceBusClient Cliente { get; }
    public ClienteServiceBus(ConfiguracionAzure config) => Cliente = new ServiceBusClient(config.ServiceBusConnectionString!);
    public ValueTask DisposeAsync() => Cliente.DisposeAsync();
}

public sealed class PublicadorEventosServiceBus : IPublicadorEventos, IAsyncDisposable
{
    private readonly ServiceBusSender _sender;

    public PublicadorEventosServiceBus(ClienteServiceBus bus, ConfiguracionAzure config) =>
        _sender = bus.Cliente.CreateSender(config.ColaAlertas);

    public async Task PublicarAlertaAsync(int alertaId, CancellationToken ct = default)
    {
        var mensaje = new ServiceBusMessage(Encoding.UTF8.GetBytes($"{{\"alertaId\":{alertaId}}}"))
        {
            ContentType = "application/json",
            Subject = "alerta",
            MessageId = $"alerta-{alertaId}"
        };
        await _sender.SendMessageAsync(mensaje, ct);
    }

    public ValueTask DisposeAsync() => _sender.DisposeAsync();
}

public sealed class ColaTelemetriaServiceBus : IColaTelemetria, IAsyncDisposable
{
    private readonly ServiceBusSender _sender;

    public ColaTelemetriaServiceBus(ClienteServiceBus bus, ConfiguracionAzure config) =>
        _sender = bus.Cliente.CreateSender(config.ColaTelemetria);

    public async Task EncolarAsync(string mensajeJson, CancellationToken ct = default)
    {
        var mensaje = new ServiceBusMessage(Encoding.UTF8.GetBytes(mensajeJson))
        {
            ContentType = "application/json",
            Subject = "telemetria-http"
        };
        await _sender.SendMessageAsync(mensaje, ct);
    }

    public ValueTask DisposeAsync() => _sender.DisposeAsync();
}
