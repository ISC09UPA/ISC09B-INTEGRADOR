using AlimentadorInteligente.Application.DTOs;
using AlimentadorInteligente.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AlimentadorInteligente.API.Controllers;

/// <summary>Identificación de la mascota a partir de una foto (Azure OpenAI con visión).</summary>
[ApiController]
[Authorize]
[Route("api/identificaciones")]
public class IdentificacionesController(IIdentificacionService identificacion) : ControllerBase
{
    /// <summary>Margen sobre los 5 MB de la foto para los campos del formulario.</summary>
    private const long LimitePeticion = 6_000_000;

    /// <summary>Sube la foto (multipart: campo "foto") y devuelve especie, raza, cuidados y su URL.</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(LimitePeticion)]
    [RequestFormLimits(MultipartBodyLengthLimit = LimitePeticion)]
    public async Task<ActionResult<IdentificacionDto>> Identificar(IFormFile? foto, CancellationToken ct)
    {
        if (foto is null)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["foto"] = ["Adjunta una foto de tu mascota."]
            }));
        }

        await using var contenido = foto.OpenReadStream();
        return Ok(await identificacion.IdentificarAsync(contenido, foto.ContentType, foto.Length, ct));
    }
}
