using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Infrastructure.Options;

namespace ProyectoInteligente.Infrastructure.Services;

public class AzureServiceBusPublisher : IEventPublisher, IAsyncDisposable
{
    private readonly ServiceBusClient? _client;
    private readonly ServiceBusSender? _sender;
    private readonly ILogger<AzureServiceBusPublisher> _logger;

    public AzureServiceBusPublisher(AzureServiceBusOptions options, ILogger<AzureServiceBusPublisher> logger)
    {
        _logger = logger;
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
        {
            _logger.LogWarning("AzureServiceBus:ConnectionString no esta configurada: los eventos no se publicaran.");
            return;
        }
        try
        {
            _client = new ServiceBusClient(options.ConnectionString);
            _sender = _client.CreateSender(options.Queue);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Cadena de conexion de Service Bus no valida");
        }
    }

    // a failed publish must never break the request that triggered it
    public async Task PublishAsync(string tipo, object datos, CancellationToken ct = default)
    {
        if (_sender == null) return;
        try
        {
            var cuerpo = JsonSerializer.Serialize(new { tipo, datos, creadoEn = DateTime.UtcNow });
            await _sender.SendMessageAsync(new ServiceBusMessage(cuerpo) { Subject = tipo, ContentType = "application/json" }, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo publicar el evento {Tipo}", tipo);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_sender != null) await _sender.DisposeAsync();
        if (_client != null) await _client.DisposeAsync();
    }
}
