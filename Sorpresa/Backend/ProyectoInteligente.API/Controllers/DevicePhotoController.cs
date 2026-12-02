using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProyectoInteligente.Application.Common.Interfaces;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Domain.Entities;
using ProyectoInteligente.Domain.Enums;
using ProyectoInteligente.Infrastructure.Hubs;

namespace ProyectoInteligente.API.Controllers;

[ApiController]
[Route("api/v1/device")]
public class DevicePhotoController(IAppDbContext db, IConfiguration config, IHubContext<ClinicHub> hub) : ControllerBase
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

        db.OcupacionesSala.Add(new OcupacionSala { Personas = personas });

        var valor = await db.Configuraciones.Where(c => c.Clave == "capacidad_sala").Select(c => c.Valor).FirstOrDefaultAsync(ct);
        if (int.TryParse(valor, out var capacidad) && personas >= capacidad
            && !await db.Alertas.AnyAsync(a => a.Tipo == TipoAlerta.SalaLlena && !a.Leida, ct))
            db.Alertas.Add(new Alerta { Tipo = TipoAlerta.SalaLlena, Mensaje = $"Sala llena: {personas} personas (capacidad {capacidad})" });

        await db.SaveChangesAsync(ct);
        await hub.Ocupacion(personas, capacidad);
        return Ok(new { personas });
    }
}
