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

        try
        {
            // Cada mensaje es como una petición: su propio scope con su DbContext.
            await using var scope = scopes.CreateAsyncScope();
            var servicios = scope.ServiceProvider;

            switch (mensaje.Subject)
            {
                case MensajesMaqueta.CajonCambio:
                    var cajon = Leer<CajonCambioMensaje>(mensaje);
                    await servicios.GetRequiredService<ICajonesService>()
                        .RegistrarCambioSensorAsync(cajon.Cajon, cajon.Ocupado, Utc(cajon.Fecha));
                    break;

                case MensajesMaqueta.PlumaVehiculo:
                    var vehiculo = Leer<PlumaVehiculoMensaje>(mensaje);
                    if (vehiculo.SolicitudId == Guid.Empty || string.IsNullOrWhiteSpace(vehiculo.FotoBlob))
                        throw new JsonException("Faltan solicitudId o fotoBlob.");
                    await servicios.GetRequiredService<IPlumaService>()
                        .ProcesarVehiculoDeMaquetaAsync(vehiculo.SolicitudId, vehiculo.FotoBlob);
                    break;

                case MensajesMaqueta.PlumaEstado:
                    var pluma = Leer<PlumaEstadoMensaje>(mensaje);
                    await servicios.GetRequiredService<IPlumaService>()
                        .RegistrarCambioEstadoAsync(pluma.Abierta, Utc(pluma.Fecha));
                    break;

                default:
                    await args.DeadLetterMessageAsync(mensaje, "AsuntoDesconocido",
                        $"Subject \"{mensaje.Subject}\" no es un mensaje de la maqueta.");
                    return;
            }

            await args.CompleteMessageAsync(mensaje);
            logger.LogInformation("[Maqueta] Procesado {Asunto}", mensaje.Subject);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            logger.LogWarning(ex, "[Maqueta] Mensaje {Asunto} mal formado: {Cuerpo}", mensaje.Subject, mensaje.Body);
            await args.DeadLetterMessageAsync(mensaje, "MensajeMalFormado", ex.Message);
        }
        catch (Exception ex) when (ex is ExcepcionNoEncontrado or ExcepcionDominio or ExcepcionConflicto)
        {
            // Los datos no tienen sentido (por ejemplo, el cajón 9): reintentarlo daría lo mismo.
            logger.LogWarning("[Maqueta] Mensaje {Asunto} rechazado: {Motivo}", mensaje.Subject, ex.Message);
            await args.DeadLetterMessageAsync(mensaje, "DatosInvalidos", ex.Message);
        }
        catch (Exception ex)
        {
            // Por ejemplo, la base no respondió: se devuelve a la cola para reintentarlo.
            logger.LogError(ex, "[Maqueta] Falló {Asunto}; se reintentará.", mensaje.Subject);
            await args.AbandonMessageAsync(mensaje);
        }
    }

    private static T Leer<T>(ServiceBusReceivedMessage mensaje) =>
        mensaje.Body.ToObjectFromJson<T>(MensajesMaqueta.Json)
        ?? throw new JsonException("El mensaje viene vacío.");

    /// <summary>Si la Pi no manda la fecha, se usa la hora en que llegó.</summary>
    private DateTime Utc(DateTimeOffset? fecha) => (fecha ?? reloj.GetUtcNow()).UtcDateTime;
}
