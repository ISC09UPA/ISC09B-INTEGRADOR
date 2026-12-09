using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/actuators")]
public sealed class ActuadoresController : ControllerBase
{
    private readonly IActuadoresService _actuadores;

    public ActuadoresController(IActuadoresService actuadores) => _actuadores = actuadores;

    [HttpGet("state")]
    public async Task<ActionResult<ActuadoresEstadoDto>> State(CancellationToken ct) =>
        Ok(await _actuadores.ObtenerEstadoAsync(ct));

    [Authorize(Roles = "Administrador")]
    [HttpPost("light")]
    public async Task<ActionResult<ActuadoresEstadoDto>> Light([FromBody] ActuadorBoolDto request, CancellationToken ct) =>
        Ok(await _actuadores.AlternarLuzAsync(request.Valor, ct));

    [Authorize(Roles = "Administrador")]
    [HttpPost("windows")]
    public async Task<ActionResult<ActuadoresEstadoDto>> Windows([FromBody] ActuadorBoolDto request, CancellationToken ct) =>
        Ok(await _actuadores.AlternarVentanasAsync(request.Valor, ct));

    [Authorize(Roles = "Administrador")]
    [HttpPost("pump")]
    public async Task<ActionResult<ActuadoresEstadoDto>> Pump([FromBody] ActuadorBoolDto request, CancellationToken ct)
    {
        try
        {
            return Ok(await _actuadores.AlternarBombaAsync(request.Valor, ct));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { mensaje = ex.Message });
        }
    }
}

public sealed record ActuadorBoolDto(bool Valor);
