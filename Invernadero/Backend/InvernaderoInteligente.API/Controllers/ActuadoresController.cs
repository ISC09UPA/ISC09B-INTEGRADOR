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
}

public sealed record ActuadorBoolDto(bool Valor);
