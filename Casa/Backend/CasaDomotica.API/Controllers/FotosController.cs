using System.Text.RegularExpressions;
using CasaDomotica.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CasaDomotica.API.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public class FotosController : ControllerBase
{
    private readonly IAlmacenFotos _fotos;

    public FotosController(IAlmacenFotos fotos)
    {
        _fotos = fotos;
    }

    /// <summary>Últimas fotos de accesos guardadas en Blob Storage (con enlace temporal de 30 min).</summary>
    [HttpGet("fotos")]
    public async Task<IActionResult> Listar([FromQuery] int max = 40, CancellationToken ct = default)
    {
        if (!_fotos.Configurado)
        {
            return Ok(Array.Empty<FotoDto>());
        }

        try
        {
            return Ok(await _fotos.ListarAsync(Math.Clamp(max, 1, 100), ct));
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { mensaje = "No se pudo leer Blob Storage: " + ex.Message });
        }
    }

    /// <summary>Borra una foto del contenedor. El nombre tiene la forma yyyy-MM-dd/HH-mm-ss_resultado_zona_etiqueta.jpg</summary>
    [HttpDelete("fotos")]
    public async Task<IActionResult> Borrar([FromQuery] string nombre, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nombre)
            || !Regex.IsMatch(nombre, @"^\d{4}-\d{2}-\d{2}/[^/\\]+\.jpg$"))
        {
            return BadRequest(new { mensaje = "Nombre de foto no válido." });
        }

        if (!_fotos.Configurado)
        {
            return StatusCode(501, new { mensaje = "Blob Storage no está configurado." });
        }

        try
        {
            var borrada = await _fotos.BorrarAsync(nombre, ct);
            return borrada
                ? Ok(new { mensaje = "Foto borrada." })
                : NotFound(new { mensaje = "La foto ya no existe." });
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { mensaje = "No se pudo borrar la foto: " + ex.Message });
        }
    }
}