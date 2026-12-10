using AlimentadorInteligente.Application.Abstractions;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging;

namespace AlimentadorInteligente.Infrastructure.Mensajeria;

/// <summary>
/// Publica en la cola "alertas" solo el id: el push y el correo los manda <see cref="ProcesadorAlertasJob"/>
/// en segundo plano. Si el envío falla, la alerta se despacha en el proceso para no perderla.
/// </summary>
public class ColaAlertasServiceBus(
    ServiceBusSender remitente, ColaAlertasEnProceso respaldo, ILogger<ColaAlertasServiceBus> logger) : IColaAlertas
{
    public async Task PublicarAsync(int alertaId, CancellationToken ct = default)
    {
        var mensaje = new ServiceBusMessage(MensajeAlerta.Codificar(alertaId))
        {
            ContentType = "application/json",
            // Deduplicación del lado del Service Bus si la cola tiene detección de duplicados activada
            MessageId = MensajeAlerta.Id(alertaId)
        };

        try
        {
            await remitente.SendMessageAsync(mensaje, ct);
        }
        catch (Exception ex)
        {
            // Una alerta nunca se pierde porque la cola no responda: se notifica desde este proceso
            logger.LogWarning(ex, "No se pudo publicar la alerta {AlertaId} en la cola; se despacha en proceso", alertaId);
            await respaldo.DespacharAsync(alertaId, ct);
        }
    }
}
