using System.Text.Json;
using Azure.Messaging.ServiceBus;
using EstacionamientoInteligente.Application.Interfaces;
using EstacionamientoInteligente.Domain.Comun;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EstacionamientoInteligente.Infrastructure.Azure.ServiceBus;

/// <summary>
/// Proceso en segundo plano que escucha la cola <c>eventos-maqueta</c> mientras la API está prendida
/// y le pasa cada mensaje de la Raspberry Pi al service que corresponde.
/// </summary>
/// <remarks>
/// Lee de uno en uno para respetar el orden (por ejemplo, entra el auto y luego se ocupa el cajón).
/// Si un mensaje falla, Service Bus lo vuelve a entregar; después de varios intentos lo manda a la
/// cola de mensajes muertos (dead-letter). Un mensaje mal formado o con datos inválidos va directo
/// ahí, sin reintentos, para no frenar a los que vienen detrás.
/// </remarks>
public class ConsumidorEventosMaqueta(
    ServiceBusClient cliente,
    IOptions<OpcionesServiceBus> opciones,
    IServiceScopeFactory scopes,
    TimeProvider reloj,
    ILogger<ConsumidorEventosMaqueta> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var procesador = cliente.CreateProcessor(opciones.Value.ColaEventos, new ServiceBusProcessorOptions
        {
            MaxConcurrentCalls = 1,
            AutoCompleteMessages = false
        });

        procesador.ProcessMessageAsync += ProcesarAsync;
        procesador.ProcessErrorAsync += e =>
        {
            logger.LogError(e.Exception, "Error de Service Bus en {Cola} ({Origen}).", e.EntityPath, e.ErrorSource);
            return Task.CompletedTask;
        };

        await procesador.StartProcessingAsync(stoppingToken);
        logger.LogInformation("Escuchando la cola {Cola}.", opciones.Value.ColaEventos);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // La API se está apagando.
        }

        await procesador.StopProcessingAsync();
    }

    private async Task ProcesarAsync(ProcessMessageEventArgs args)
    {
        var mensaje = args.Message;
        string? evento = null;

        try
        {
            // Cada mensaje es como una petición: su propio scope con su DbContext.
            await using var scope = scopes.CreateAsyncScope();
            var servicios = scope.ServiceProvider;

            // El tipo de mensaje viene dentro del JSON, en "evento".
            evento = Leer<EventoMaqueta>(mensaje).Evento?.Trim().ToLowerInvariant();

            switch (evento)
            {
                case MensajesMaqueta.Cajones:
                    var cajones = Leer<CajonesMensaje>(mensaje);
                    if (cajones.Cajones is not { Count: > 0 })
                        throw new JsonException("El mensaje no trae la lista de cajones.");

                    // Llega el estado de los 4; los que no cambiaron el service los ignora.
                    var servicioCajones = servicios.GetRequiredService<ICajonesService>();
                    foreach (var c in cajones.Cajones)
                        await servicioCajones.RegistrarCambioSensorAsync(c.Numero, c.Ocupado, Utc(cajones.Hora));
                    break;

                case MensajesMaqueta.Acceso:
                    var acceso = Leer<AccesoMensaje>(mensaje);
                    // El id viene en el JSON y también como CorrelationId; con uno basta.
                    var idEvento = acceso.IdEvento
                        ?? (Guid.TryParse(mensaje.CorrelationId, out var id) ? id : (Guid?)null);
                    if (idEvento is null || idEvento == Guid.Empty)
                        throw new JsonException("Falta id_evento.");

                    // Sin foto (falló la cámara o la subida a Blob) el auto se registra igual,
                    // como placa no legible, para que la app vea la entrada.
                    if (string.IsNullOrWhiteSpace(acceso.Foto))
                        logger.LogWarning("[Maqueta] Acceso {Id} llegó sin foto; se registra como placa no legible.", idEvento);

                    await servicios.GetRequiredService<IPlumaService>()
                        .ProcesarVehiculoDeMaquetaAsync(idEvento.Value, acceso.Foto);
                    break;

                case MensajesMaqueta.Pluma:
                    var pluma = Leer<PlumaMensaje>(mensaje);
                    await servicios.GetRequiredService<IPlumaService>()
                        .RegistrarCambioEstadoAsync(pluma.Abierta, Utc(pluma.Hora));
                    break;

                default:
                    await args.DeadLetterMessageAsync(mensaje, "EventoDesconocido",
                        $"\"evento\": \"{evento}\" no es un mensaje de la maqueta.");
                    return;
            }

            await args.CompleteMessageAsync(mensaje);
            logger.LogInformation("[Maqueta] Procesado {Evento}", evento);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            logger.LogWarning(ex, "[Maqueta] Mensaje {Evento} mal formado: {Cuerpo}", evento ?? "(sin evento)", mensaje.Body);
            await args.DeadLetterMessageAsync(mensaje, "MensajeMalFormado", ex.Message);
        }
        catch (Exception ex) when (ex is ExcepcionNoEncontrado or ExcepcionDominio or ExcepcionConflicto)
        {
            // Los datos no tienen sentido (por ejemplo, el cajón 9): reintentarlo daría lo mismo.
            logger.LogWarning("[Maqueta] Mensaje {Evento} rechazado: {Motivo}", evento, ex.Message);
            await args.DeadLetterMessageAsync(mensaje, "DatosInvalidos", ex.Message);
        }
        catch (Exception ex)
        {
            // Por ejemplo, la base no respondió: se devuelve a la cola para reintentarlo.
            logger.LogError(ex, "[Maqueta] Falló {Evento}; se reintentará.", evento);
            await args.AbandonMessageAsync(mensaje);
        }
    }

    private static T Leer<T>(ServiceBusReceivedMessage mensaje) =>
        mensaje.Body.ToObjectFromJson<T>(MensajesMaqueta.Json)
        ?? throw new JsonException("El mensaje viene vacío.");

    /// <summary>Si la Pi no manda la fecha, se usa la hora en que llegó.</summary>
    private DateTime Utc(DateTimeOffset? fecha) => (fecha ?? reloj.GetUtcNow()).UtcDateTime;
}
