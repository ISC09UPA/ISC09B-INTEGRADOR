using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using ProyectoInteligente.Application.Interfaces;

namespace ProyectoInteligente.API.Controllers;

[ApiController]
[Route("api/v1/device")]
public class DevicePhotoController(IConfiguration config, IOcupacionService ocupacion) : ControllerBase
{
    private static readonly string[] AllowedTypes = { "image/jpeg", "image/png", "image/bmp" };
    private const long MaxBytes = 10 * 1024 * 1024;

    [HttpPost("photo")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Photo(IFormFile image, CancellationToken ct)
    {
        var expected = config["Device:ApiKey"];
        var sent = Request.Headers["X-Device-Key"].ToString();
        if (string.IsNullOrEmpty(expected) ||
            !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(sent)))
            return Unauthorized();

        if (image == null || image.Length == 0) return BadRequest(new { message = "Falta la imagen" });
        if (image.Length > MaxBytes) return BadRequest(new { message = "La imagen supera 10 MB" });
        if (!AllowedTypes.Contains(image.ContentType)) return BadRequest(new { message = "Formato no soportado" });

        // resolved here, after the key check, so missing Azure keys can't break the 401
        var vision = HttpContext.RequestServices.GetRequiredService<IPeopleCounterService>();

        await using var stream = image.OpenReadStream();
        var conteo = await vision.CountAsync(stream, ct);
        var personas = Convert.ToInt32(conteo.TotalPeople);

        await ocupacion.RegistrarAsync(personas, null, ct);
        return Ok(new { personas });
    }
}
