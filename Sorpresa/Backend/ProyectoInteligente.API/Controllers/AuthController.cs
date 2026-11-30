using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProyectoInteligente.Application.Common.Interfaces;
using ProyectoInteligente.Application.DTOs;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Domain.Entities;

namespace ProyectoInteligente.API.Controllers;

[ApiController]
[Route("api/v1/auth")]
public class AuthController(IAppDbContext db, ITokenService tokens, IEmailTokenService emailTokens, IEmailService email, IConfiguration config) : ControllerBase
{
    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest req, CancellationToken ct)
    {
        var user = await db.Usuarios.Include(u => u.Rol)
            .FirstOrDefaultAsync(u => u.Correo == req.Correo, ct);

        if (user == null || !BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
            return Unauthorized(new { message = "Invalid credentials" });

        if (!user.Activo)
            return StatusCode(403, new { message = "Tu cuenta no está activa. Si te acabas de registrar, confirma tu correo." });

        return new LoginResponse(tokens.Create(user), user.Nombre, user.Rol.Nombre);
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest req, CancellationToken ct)
    {
        var correo = req.Correo.Trim().ToLowerInvariant();
        if (await db.Usuarios.AnyAsync(u => u.Correo == correo, ct))
            return Conflict(new { message = "El correo ya está registrado" });

        var rol = await db.Roles.FirstOrDefaultAsync(r => r.Nombre == "paciente", ct);
        if (rol == null) return StatusCode(500, new { message = "Rol paciente no existe" });

        var usuario = new Usuario
        {
            Nombre = req.Nombre.Trim(),
            Correo = correo,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password),
            RolId = rol.Id,
            Activo = false
        };
        db.Usuarios.Add(usuario);
        await db.SaveChangesAsync(ct);

        var enviado = await EnviarConfirmacion(usuario, ct);
        return StatusCode(201, new
        {
            message = enviado
                ? "Usuario registrado. Revisa tu correo para confirmar tu cuenta."
                : "Usuario registrado, pero no se pudo enviar el correo. Solicita el reenvío."
        });
    }

    [HttpGet("confirm")]
    public async Task<ContentResult> Confirm([FromQuery] string? token, CancellationToken ct)
    {
        if (!emailTokens.TryValidate(token, out var userId))
            return Pagina("Enlace no válido o vencido", "Solicita un nuevo correo de confirmación desde la app.", 400);

        var user = await db.Usuarios.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null)
            return Pagina("Enlace no válido o vencido", "Solicita un nuevo correo de confirmación desde la app.", 400);

        if (!user.Activo)
        {
            user.Activo = true;
            await db.SaveChangesAsync(ct);
        }
        return Pagina("¡Correo confirmado!", "Ya puedes iniciar sesión en la app.", 200);
    }

    [HttpPost("resend-confirmation")]
    public async Task<IActionResult> ResendConfirmation(ResendRequest req, CancellationToken ct)
    {
        var correo = req.Correo.Trim().ToLowerInvariant();
        var user = await db.Usuarios.FirstOrDefaultAsync(u => u.Correo == correo, ct);
        if (user is { Activo: false }) await EnviarConfirmacion(user, ct);

        return Ok(new { message = "Si la cuenta existe y está pendiente, te enviamos un correo de confirmación." });
    }

    private Task<bool> EnviarConfirmacion(Usuario usuario, CancellationToken ct)
    {
        var baseUrl = (config["App:PublicUrl"] ?? $"{Request.Scheme}://{Request.Host}").TrimEnd('/');
        var enlace = $"{baseUrl}/api/v1/auth/confirm?token={Uri.EscapeDataString(emailTokens.Create(usuario.Id))}";
        var html = $"""
            <div style="font-family:Arial,sans-serif;max-width:480px;margin:auto">
              <h2>Consultorio Inteligente</h2>
              <p>Hola {WebUtility.HtmlEncode(usuario.Nombre)}, gracias por registrarte.</p>
              <p>Confirma tu correo para activar tu cuenta:</p>
              <p><a href="{enlace}" style="background:#0f766e;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none">Confirmar mi correo</a></p>
              <p style="color:#666;font-size:12px">El enlace vence en 24 horas. Si no creaste esta cuenta, ignora este mensaje.</p>
            </div>
            """;
        return email.SendAsync(usuario.Correo, "Confirma tu cuenta en Consultorio Inteligente", html, ct);
    }

    private static ContentResult Pagina(string titulo, string mensaje, int status) => new()
    {
        StatusCode = status,
        ContentType = "text/html; charset=utf-8",
        Content = $"""
            <!doctype html><html lang="es"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{titulo}</title></head>
            <body style="font-family:Arial,sans-serif;text-align:center;padding:48px 20px">
              <h2>{titulo}</h2><p>{mensaje}</p>
            </body></html>
            """
    };

    // lets the app validate a stored token and read the role; also a quick check that roles work
    [Authorize]
    [HttpGet("me")]
    public IActionResult Me() => Ok(new
    {
        id = User.FindFirst("sub")?.Value,
        nombre = User.Identity?.Name,
        rol = User.FindFirst("role")?.Value,
        esDoctor = User.IsInRole("doctor")
    });
}
