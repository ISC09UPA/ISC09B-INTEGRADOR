using AlimentadorInteligente.Application.DTOs;
using AlimentadorInteligente.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AlimentadorInteligente.API.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(IAuthService auth) : ControllerBase
{
    [HttpPost("registro")]
    public async Task<ActionResult<AuthResponse>> Registrar(RegistroRequest request, CancellationToken ct)
        => Ok(await auth.RegistrarAsync(request, ct));

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct)
        => Ok(await auth.LoginAsync(request, ct));

    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest request, CancellationToken ct)
        => Ok(await auth.RefreshAsync(request, ct));

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequest request, CancellationToken ct)
    {
        await auth.LogoutAsync(request, ct);
        return NoContent();
    }

    /// <summary>Usuario de la sesión actual y si es administrador.</summary>
    [Authorize]
    [HttpGet("yo")]
    public async Task<ActionResult<YoDto>> Yo(CancellationToken ct)
        => Ok(await auth.ObtenerYoAsync(ct));

    /// <summary>Registra el token de Expo del celular para recibir notificaciones push.</summary>
    [Authorize]
    [HttpPut("push-token")]
    public async Task<IActionResult> GuardarPushToken(PushTokenRequest request, CancellationToken ct)
    {
        await auth.GuardarPushTokenAsync(request, ct);
        return NoContent();
    }

    /// <summary>Preferencias de notificación del usuario de la sesión (correo de alertas).</summary>
    [Authorize]
    [HttpGet("preferencias")]
    public async Task<ActionResult<PreferenciasDto>> Preferencias(CancellationToken ct)
        => Ok(await auth.ObtenerPreferenciasAsync(ct));

    /// <summary>Activa o desactiva los correos de alertas; las notificaciones push no dependen de esto.</summary>
    [Authorize]
    [HttpPut("preferencias")]
    public async Task<IActionResult> ActualizarPreferencias(ActualizarPreferenciasRequest request, CancellationToken ct)
    {
        await auth.ActualizarPreferenciasAsync(request, ct);
        return NoContent();
    }
}
