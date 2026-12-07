using EstacionamientoInteligente.Application.Interfaces;
using EstacionamientoInteligente.Domain.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstacionamientoInteligente.API.Controllers;

/// <summary>Control de la pluma de acceso.</summary>
[ApiController]
[Route("api/pluma")]
[Tags("Escáner y pluma")]
[Authorize]
public class PlumaController(IPlumaService pluma) : ControllerBase
{
    /// <summary>Si la pluma está abierta o cerrada. Usuario y Administrador.</summary>
    [HttpGet("estado")]
    [ProducesResponseType<EstadoPlumaDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<EstadoPlumaDto>> Estado() =>
        Ok(await pluma.ObtenerEstadoAsync());
}
