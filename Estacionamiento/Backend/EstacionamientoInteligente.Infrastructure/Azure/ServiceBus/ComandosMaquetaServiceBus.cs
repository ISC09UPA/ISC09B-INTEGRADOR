using Azure.Messaging.ServiceBus;
using EstacionamientoInteligente.Application.Interfaces.Externos;
using EstacionamientoInteligente.Domain.DTOs;
using EstacionamientoInteligente.Domain.Enums;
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
    ILogger<ComandosMaquetaServiceBus> logger) : IComandosMaqueta, IAsyncDisposable
{
    // Un solo sender para toda la API: es seguro usarlo desde varios hilos.
    private readonly ServiceBusSender sender = cliente.CreateSender(opciones.Value.ColaComandos);

    public Task ResponderPasoAsync(Guid solicitudId, ResultadoPasoDto resultado)
    {
        var contenido = new PlumaRespuestaMensaje(
            solicitudId,
            resultado.Accion == AccionPluma.Abrir ? "abrir" : "negar",
            resultado.Tipo == TipoPaso.Entrada ? "entrada" : "salida",
            resultado.Placa);

        // El CorrelationId le dice a la Pi de qué foto es la respuesta.
        return EnviarAsync(MensajesMaqueta.PlumaRespuesta, contenido, solicitudId.ToString());
    }

    public Task AbrirPlumaAsync(string? motivo) =>
        EnviarAsync(MensajesMaqueta.PlumaAbrir, new PlumaAbrirMensaje(motivo), correlacion: null);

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

    public ValueTask DisposeAsync() => sender.DisposeAsync();
}
