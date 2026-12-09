using CiudadInteligente.Application.Interfaces;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace CiudadInteligente.Telemetria.Functions;

public class FuncionesTelemetria
{
    private readonly ITelemetriaService _telemetria;
    private readonly ILogger<FuncionesTelemetria> _log;

    public FuncionesTelemetria(ITelemetriaService telemetria, ILogger<FuncionesTelemetria> log)
    {
        _telemetria = telemetria;
        _log = log;
    }

    // Raspberry -> IoT Hub -> (ruta) -> cola "telemetria" -> ESTA FUNCIÓN -> Azure SQL
    // Si lanza una excepción, Service Bus reintenta el mensaje (hasta 10 entregas).
    [Function("ProcesarTelemetria")]
    public async Task ProcesarTelemetria(
        [ServiceBusTrigger("%SERVICEBUS_QUEUE_TELEMETRIA%", Connection = "SERVICEBUS_CONNECTION_STRING")] string mensaje,
        FunctionContext contexto)
    {
        try
        {
            var r = await _telemetria.ProcesarJsonAsync(mensaje, contexto.CancellationToken);
            _log.LogInformation("Telemetría procesada: {Procesados} eventos ({Ignorados} ignorados), plan enviado: {Plan}, alertas: {Alertas}",
                r.EventosProcesados, r.EventosIgnorados, r.PlanEnviado, r.AlertasCreadas.Count);
        }
        catch (FormatException ex)
        {
            // Mensaje mal formado: reintentar no sirve, se registra y se descarta
            _log.LogWarning("Mensaje de telemetría descartado: {Error}. Contenido: {Mensaje}", ex.Message,
                mensaje.Length > 500 ? mensaje[..500] : mensaje);
        }
    }

    // Cada 2 minutos: si la Raspberry dejó de mandar datos, crea una alerta para el administrador
    [Function("RevisarConexionRaspberry")]
    public async Task RevisarConexion([TimerTrigger("0 */2 * * * *")] TimerInfo timer, FunctionContext contexto)
    {
        if (await _telemetria.RevisarConexionDispositivoAsync(contexto.CancellationToken))
            _log.LogWarning("La Raspberry dejó de enviar telemetría: alerta creada");
    }
}
