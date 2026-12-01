using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/predictions")]
public sealed class PredictionsController : ControllerBase
{
    private readonly IPrediccionRiegoRepository _predicciones;

    public PredictionsController(IPrediccionRiegoRepository predicciones) => _predicciones = predicciones;

    [HttpGet]
    public async Task<IActionResult> Ultimas([FromQuery] int cantidad = 20, CancellationToken ct = default)
    {
        var predicciones = await _predicciones.ObtenerUltimasAsync(cantidad, ct);
        return Ok(predicciones);
    }
}
