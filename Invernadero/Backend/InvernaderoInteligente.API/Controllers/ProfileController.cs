using System.Security.Claims;
using InvernaderoInteligente.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Route("api/profile")]
[Authorize]
public sealed class ProfileController : ControllerBase
{
    private readonly AppDbContext _context;

    public ProfileController(AppDbContext context) => _context = context;

    [HttpGet]
    public async Task<IActionResult> Perfil(CancellationToken ct)
    {
        var usuario = await UsuarioActualAsync(ct);
        if (usuario is null) return Unauthorized();

        return Ok(PerfilDe(usuario));
    }

    [HttpPatch]
    public async Task<IActionResult> Actualizar([FromBody] ActualizarPerfilDto request, CancellationToken ct)
    {
        var usuario = await UsuarioActualAsync(ct);
        if (usuario is null) return Unauthorized();

        if (!string.IsNullOrWhiteSpace(request.NombreCompleto))
            usuario.nombre = request.NombreCompleto;
        if (!string.IsNullOrWhiteSpace(request.Email))
            usuario.correo = request.Email;

        await _context.SaveChangesAsync(ct);
        return Ok(PerfilDe(usuario));
    }

    [HttpGet("preferences")]
    public IActionResult Preferencias() =>
        Ok(new PreferenciasDto("°C y litros", "Español", "Claro"));

    [HttpPatch("preferences")]
    public IActionResult ActualizarPreferencias([FromBody] PreferenciasDto request) =>
        Ok(request);

    [HttpGet("notifications")]
    public IActionResult Notificaciones() =>
        Ok(new NotificacionesDto(true, true, true, true));

    [HttpPatch("notifications")]
    public IActionResult ActualizarNotificaciones([FromBody] NotificacionesDto request) =>
        Ok(request);

    [HttpGet("guide")]
    public IActionResult Guia() =>
        Ok(new GuiaDto(
            "Guía de conexión y diagnóstico",
            new[]
            {
                new SeccionGuiaDto("Conectar la Raspberry Pi", "Conecta el dispositivo GH-001 a la red local del invernadero y verifica que la luz de estado quede en verde fijo."),
                new SeccionGuiaDto("Diagnóstico de sensores", "Revisa en la pantalla de dispositivos que cada sensor reporte lecturas actualizadas."),
                new SeccionGuiaDto("Riego manual", "Usa la pestaña Riego para activar la bomba por el tiempo deseado.")
            }));

    private async Task<InvernaderoInteligente.Domain.Entities.Usuario?> UsuarioActualAsync(CancellationToken ct)
    {
        var idClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(idClaim, out var id))
            return null;
        return await _context.Usuarios.FirstOrDefaultAsync(u => u.id_Usuario == id, ct);
    }

    private static PerfilDto PerfilDe(InvernaderoInteligente.Domain.Entities.Usuario usuario)
    {
        var esAdmin = usuario.rol == InvernaderoInteligente.Domain.Entities.Roles.Administrador;
        return new PerfilDto(
            usuario.nombre,
            usuario.correo,
            usuario.rol,
            esAdmin ? "Puede gestionar plantas, dispositivos y usuarios." : "Puede consultar el estado del invernadero.");
    }
}

public sealed record ActualizarPerfilDto(string? NombreCompleto, string? Email);
