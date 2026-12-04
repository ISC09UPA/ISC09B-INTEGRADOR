using AlmacenInteligente.Application.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace AlmacenInteligente.Functions.Funciones;

// Estado para el LED y el buzzer: la Raspberry lo consulta cada 10 segundos con su x-functions-key.
// Prende el LED de cada espacio que aparezca en alertasActivas y suena el buzzer cuando aparece uno nuevo.
public class EstadoDispositivo(IEstadoDispositivoService servicio, ILogger<EstadoDispositivo> log)
{
    [Function("EstadoDispositivo")]
    public async Task<IActionResult> Obtener(
        [HttpTrigger(AuthorizationLevel.Function, "get", Route = "estado/{dispositivoId}")] HttpRequest req,
        string dispositivoId,
        CancellationToken ct)
    {
        var resultado = await servicio.ObtenerAsync(dispositivoId, ct);
        if (!resultado.EsExito)
            return new BadRequestObjectResult(new { error = resultado.Error });

        log.LogInformation("Estado para {Dispositivo}: {Alertas} espacio(s) con alerta.", dispositivoId, resultado.Valor!.AlertasActivas.Count);
        return new OkObjectResult(resultado.Valor);
    }
}
