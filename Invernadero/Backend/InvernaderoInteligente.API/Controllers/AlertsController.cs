using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/alerts")]
public sealed class AlertsController : ControllerBase
{
    private readonly IPrediccionRiegoRepository _predicciones;

    public AlertsController(IPrediccionRiegoRepository predicciones) => _predicciones = predicciones;

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await ConstruirAlertasAsync(ct));

    [HttpPost("read-all")]
    public async Task<IActionResult> ReadAll(CancellationToken ct) =>
        Ok(await ConstruirAlertasAsync(ct));

    private async Task<IReadOnlyList<AlertaDto>> ConstruirAlertasAsync(CancellationToken ct)
    {
        var predicciones = await _predicciones.ObtenerUltimasAsync(20, ct);

        return predicciones.Select((p, i) =>
        {
            var necesita = p.Regar == "SI";
            return new AlertaDto(
                $"a{i + 1}",
                necesita ? "alta" : "info",
                necesita ? "Necesita riego" : "Riego al día",
                necesita ? $"La maceta {p.Maceta} necesita riego." : $"La maceta {p.Maceta} está hidratada.",
                FormatearFecha(p.Fecha),
                false,
                necesita ? "droplet" : "check");
        }).ToList();
    }

    private static string FormatearFecha(DateTime fecha)
    {
        var local = fecha.ToLocalTime();
        if (local.Date == DateTime.Today)
            return $"Hoy, {local:HH:mm}";
        return local.ToString("dd MMM, HH:mm");
    }
}
