using System.Text.Json;
using AlimentadorInteligente.Application.Abstractions;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AlimentadorInteligente.Infrastructure.Mensajeria;

/// <summary>
/// Consume la cola "alertas" y llama a <see cref="IDespachadorAlertas"/>. El mensaje solo se completa
/// cuando la notificación terminó; si algo falla se abandona para que Service Bus reintente y, tras
/// MaxDeliveryCount intentos, lo mande a la cola de no entregados.
/// </summary>
public class ProcesadorAlertasJob(
    ServiceBusProcessor procesador, IServiceScopeFactory scopes, ILogger<ProcesadorAlertasJob> logger) : BackgroundService
{
    private bool _iniciado;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        procesador.ProcessMessageAsync += ProcesarAsync;
        procesador.ProcessErrorAsync += ErrorAsync;

        try
        {
            await procesador.StartProcessingAsync(stoppingToken);
            _iniciado = true;
        }
        catch (Exception ex)
        {
            // Una cola mal configurada no puede tumbar la API; AlertaService ya publica con respaldo
            logger.LogError(ex, "No se pudo iniciar el consumidor de la cola de alertas");
            return;
        }

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Apagado normal de la API
        }
    }

    public override async Task StopAsync(CancellationToken ct)
    {
        if (_iniciado) await procesador.StopProcessingAsync(ct);
        await base.StopAsync(ct);
    }

    private async Task ProcesarAsync(ProcessMessageEventArgs args)
    {
        MensajeAlerta? mensaje;
        try
        {
            mensaje = MensajeAlerta.Decodificar(args.Message.Body);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Mensaje inválido en la cola de alertas ({MensajeId}); va a la cola de no entregados",
                args.Message.MessageId);
            await args.DeadLetterMessageAsync(args.Message, "json-invalido",
                "El cuerpo no es el JSON {\"alertaId\":N}.", args.CancellationToken);
            return;
        }

        if (mensaje is null || mensaje.AlertaId <= 0)
        {
            logger.LogWarning("Mensaje sin alertaId en la cola ({MensajeId}); va a la cola de no entregados", args.Message.MessageId);
            await args.DeadLetterMessageAsync(args.Message, "sin-alerta", "El mensaje no trae un alertaId válido.",
                args.CancellationToken);
            return;
        }

        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IDespachadorAlertas>()
                .DespacharAsync(mensaje.AlertaId, args.CancellationToken);
            await args.CompleteMessageAsync(args.Message, args.CancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo notificar la alerta {AlertaId}; se reintenta", mensaje.AlertaId);
            await args.AbandonMessageAsync(args.Message, cancellationToken: args.CancellationToken);
        }
    }

    private Task ErrorAsync(ProcessErrorEventArgs args)
    {
        logger.LogError(args.Exception, "Error del consumidor de alertas ({Origen}): {Entidad}",
            args.ErrorSource, args.EntityPath);
        return Task.CompletedTask;
    }
}
