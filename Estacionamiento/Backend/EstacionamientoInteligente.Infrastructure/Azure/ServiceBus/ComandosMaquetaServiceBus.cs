using Azure.Messaging.ServiceBus;
using EstacionamientoInteligente.Application.Interfaces;
using EstacionamientoInteligente.Application.Interfaces.Externos;
using EstacionamientoInteligente.Domain.DTOs;
using EstacionamientoInteligente.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EstacionamientoInteligente.Infrastructure.Azure.ServiceBus;

/// <summary>
/// Le manda órdenes a la Raspberry Pi por la cola <c>comandos-maqueta</c>.
/// La cola descarta los mensajes que nadie lee en 1 minuto: si la Pi estaba apagada,
/// no abre la pluma mucho después.
/// </summary>
public class ComandosMaquetaServiceBus(
    ServiceBusClient cliente,
    IOptions<OpcionesServiceBus> opciones,
    IServiceScopeFactory scopes,
    TimeProvider reloj,
    ILogger<ComandosMaquetaServiceBus> logger) : IComandosMaqueta, IAsyncDisposable
{
    // Un solo sender para toda la API: es seguro usarlo desde varios hilos.
    private readonly ServiceBusSender sender = cliente.CreateSender(opciones.Value.ColaComandos);

    public async Task ResponderPasoAsync(Guid solicitudId, ResultadoPasoDto resultado)
    {
        var abrir = resultado.Accion == AccionPluma.Abrir;
        var contenido = new RespuestaAccesoMensaje(
            solicitudId,
            abrir ? "abrir" : "negar",
            resultado.Tipo == TipoPaso.Entrada ? "entrada" : "salida",
            resultado.Placa,
            resultado.Motivo.ToString());

        // La Pi solo acepta la respuesta si el CorrelationId es su id_evento.
        await EnviarAsync(MensajesMaqueta.RespuestaAcceso, contenido, solicitudId.ToString());

        if (abrir)
            RegistrarPlumaMomentanea();
    }

    /// <remarks>
    /// La Pi actual no escucha esta orden, así que la pluma física no se mueve y aquí no se
    /// registra ningún cambio de la pluma (a diferencia de la respuesta a un acceso).
    /// </remarks>
    public Task AbrirPlumaAsync(string? motivo) =>
        EnviarAsync(MensajesMaqueta.AbrirPluma, new AbrirPlumaMensaje("abrir", motivo), correlacion: null);

    private async Task EnviarAsync<T>(string asunto, T contenido, string? correlacion)
    {
        var mensaje = new ServiceBusMessage(BinaryData.FromObjectAsJson(contenido, MensajesMaqueta.Json))
        {
            Subject = asunto,
            ContentType = "application/json",
            CorrelationId = correlacion
        };

        await sender.SendMessageAsync(mensaje);
        logger.LogInformation("[Maqueta] Enviado {Asunto} {Correlacion}", asunto, correlacion);
    }

    /// <summary>
    /// Ver <see cref="OpcionesServiceBus.InferirEstadoPluma"/>: registra que la pluma se abrió y,
    /// unos segundos después, que se cerró. Corre aparte para no retrasar la respuesta a la Pi.
    /// </summary>
    private void RegistrarPlumaMomentanea()
    {
        var o = opciones.Value;
        if (!o.InferirEstadoPluma)
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                await CambiarEstadoAsync(abierta: true);
                await Task.Delay(TimeSpan.FromSeconds(o.SegundosPlumaAbierta), reloj);
                await CambiarEstadoAsync(abierta: false);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "[Maqueta] No se pudo registrar el estado de la pluma.");
            }
        });
    }

    private async Task CambiarEstadoAsync(bool abierta)
    {
        // Scope propio: esto corre fuera de la petición o del mensaje que lo originó.
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IPlumaService>()
            .RegistrarCambioEstadoAsync(abierta, reloj.GetUtcNow().UtcDateTime);
    }

    public ValueTask DisposeAsync() => sender.DisposeAsync();
}
