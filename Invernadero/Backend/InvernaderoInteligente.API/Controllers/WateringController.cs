using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/watering")]
public sealed class WateringController : ControllerBase
{
    private readonly IWateringService _watering;

    public WateringController(IWateringService watering) => _watering = watering;

    [HttpGet("state")]
    public async Task<ActionResult<EstadoRiegoDto>> State(CancellationToken ct) =>
        Ok(await _watering.ObtenerEstadoAsync(ct));

    [Authorize(Roles = "Administrador")]
    [HttpPatch("auto")]
    public async Task<ActionResult<EstadoRiegoDto>> Auto([FromBody] AlternarAutoDto request, CancellationToken ct) =>
        Ok(await _watering.AlternarAutomaticoAsync(request.Automatico, ct));

    [Authorize(Roles = "Administrador")]
    [HttpPatch("threshold")]
    public async Task<ActionResult<EstadoRiegoDto>> Threshold([FromBody] UmbralDto request, CancellationToken ct) =>
        Ok(await _watering.AjustarUmbralAsync(request.Umbral, ct));

    [Authorize(Roles = "Administrador")]
    [HttpPost("start")]
    public async Task<IActionResult> Start([FromBody] RiegoStartDto request, CancellationToken ct)
    {
        try
        {
            var (estado, evento) = await _watering.IniciarRiegoAsync(request.Segundos, ct);
            return Ok(new
            {
                estado.Automatico,
                estado.Umbral,
                estado.UmbralMin,
                estado.UmbralMax,
                estado.ManualSegundos,
                estado.ManualMin,
                estado.ManualMax,
                estado.ManualPaso,
                estado.Bomba,
                evento
            });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { mensaje = ex.Message });
        }
    }

    [Authorize(Roles = "Administrador")]
    [HttpPost("stop")]
    public async Task<ActionResult<EstadoRiegoDto>> Stop(CancellationToken ct) =>
        Ok(await _watering.DetenerRiegoAsync(ct));

    [HttpGet("events")]
    public async Task<IActionResult> Events([FromQuery] int mes, CancellationToken ct)
    {
        var eventos = await _watering.ObtenerEventosAsync(mes, ct);
        return Ok(eventos);
    }

    [HttpGet("consumption")]
    public async Task<ActionResult<ConsumoDto>> Consumption(CancellationToken ct) =>
        Ok(await _watering.ObtenerConsumoAsync(ct));
}

public sealed record AlternarAutoDto(bool Automatico);
public sealed record UmbralDto(double Umbral);
public sealed record RiegoStartDto(int Segundos);
