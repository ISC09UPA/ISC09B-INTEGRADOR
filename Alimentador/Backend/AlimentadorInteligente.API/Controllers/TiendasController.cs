using AlimentadorInteligente.Application.Abstractions;
using AlimentadorInteligente.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AlimentadorInteligente.API.Controllers;

/// <summary>Tiendas cercanas para comprar alimento (Azure Maps) y credencial del mapa del móvil.</summary>
[ApiController]
[Authorize]
[Route("api/tiendas")]
public class TiendasController(IBuscadorTiendas buscador, ICredencialMapa credenciales) : ControllerBase
{
    public const int RadioPredeterminado = 3000;
    public const int RadioMinimo = 500;
    public const int RadioMaximo = 10000;

    /// <summary>Tiendas a la redonda, ordenadas por distancia (máximo 60).</summary>
    [HttpGet("cercanas")]
    public async Task<ActionResult<IReadOnlyList<TiendaDto>>> Cercanas(
        [FromQuery] double lat, [FromQuery] double lon, [FromQuery] int radio = RadioPredeterminado,
        CancellationToken ct = default)
    {
        var errores = new Dictionary<string, string[]>();
        if (lat is < -90 or > 90) errores["lat"] = ["La latitud debe estar entre -90 y 90."];
        if (lon is < -180 or > 180) errores["lon"] = ["La longitud debe estar entre -180 y 180."];
        if (radio is < RadioMinimo or > RadioMaximo)
            errores["radio"] = [$"El radio debe estar entre {RadioMinimo} y {RadioMaximo} metros."];
        if (errores.Count > 0) return ValidationProblem(new ValidationProblemDetails(errores));

        return Ok(await buscador.BuscarAsync(lat, lon, radio, ct));
    }

    /// <summary>
    /// Credencial para el Azure Maps Web SDK v3 en el WebView: token de Entra ID ("aad") o llave de
    /// suscripción ("clave", solo en desarrollo).
    /// </summary>
    [HttpGet("credencial-mapa")]
    public async Task<ActionResult<CredencialMapaDto>> CredencialMapa(CancellationToken ct)
        => Ok(await credenciales.ObtenerAsync(ct));
}
