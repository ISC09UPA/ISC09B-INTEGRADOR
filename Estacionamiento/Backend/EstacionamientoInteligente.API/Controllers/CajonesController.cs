using EstacionamientoInteligente.API.Comun;
using EstacionamientoInteligente.Application.Interfaces;
using EstacionamientoInteligente.Domain.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstacionamientoInteligente.API.Controllers;

/// <summary>Mapa y detalle de cajones. Pantallas 2 y 3. Usuario y Administrador.</summary>
[ApiController]
[Route("api/cajones")]
[Tags("Cajones")]
[Authorize]
public class CajonesController(ICajonesService cajones) : ControllerBase
{
    /// <summary>Los 4 cajones, lugares libres y estado de la pluma.</summary>
    /// <remarks>Los cambios posteriores llegan por SignalR (evento CajonActualizado).</remarks>
    [HttpGet]
    [ProducesResponseType<MapaCajonesDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MapaCajonesDto>> ObtenerMapa() =>
        Ok(await cajones.ObtenerMapaAsync(User.ObtenerId()));

    /// <summary>Detalle de un cajón.</summary>
    /// <remarks>
    /// Un usuario solo recibe <c>vehiculo</c> si el cajón es el suyo; el administrador lo recibe siempre.
    /// </remarks>
    /// <response code="404">No existe un cajón con ese número.</response>
    [HttpGet("{numero:int}")]
    [ProducesResponseType<DetalleCajonDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DetalleCajonDto>> ObtenerDetalle(int numero) =>
        Ok(await cajones.ObtenerDetalleAsync(numero, User.ObtenerId(), User.EsAdministrador()));

    /// <summary>Libera un cajón a mano. Solo Administrador.</summary>
    /// <remarks>
    /// Si hay un auto registrado en el cajón, se le registra la salida (sin foto); no se borra nada del historial.
    /// Si la maqueta sigue viendo algo en ese sensor, el cajón se vuelve a ocupar con su siguiente lectura.
    /// </remarks>
    /// <response code="204">Cajón libre (también si ya lo estaba).</response>
    /// <response code="404">No existe un cajón con ese número.</response>
    [HttpPost("{numero:int}/liberar")]
    [Authorize(Roles = Roles.Administrador)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Liberar(int numero)
    {
        await cajones.LiberarAsync(numero);
        return NoContent();
    }
}
