using EstacionamientoInteligente.API.Comun;
using EstacionamientoInteligente.Application.Interfaces;
using EstacionamientoInteligente.Domain.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstacionamientoInteligente.API.Controllers;

/// <summary>Login y cuenta. Pantalla 1.</summary>
[ApiController]
[Route("api/auth")]
[Tags("Auth")]
public class AuthController(IAuthService auth) : ControllerBase
{
    /// <summary>Inicia sesión con el rol elegido en el selector. Público.</summary>
    /// <response code="401">Correo o contraseña incorrectos, o el rol no coincide con la cuenta.</response>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TokenResponse>> Login(LoginRequest request) =>
        Ok(await auth.IniciarSesionAsync(request));

    /// <summary>Crea una cuenta con rol Usuario. Público.</summary>
    /// <response code="409">Ya existe una cuenta con ese correo.</response>
    [HttpPost("registro")]
    [AllowAnonymous]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TokenResponse>> Registro(RegistroRequest request) =>
        StatusCode(StatusCodes.Status201Created, await auth.RegistrarAsync(request));

    /// <summary>Datos de quien inició sesión y sus placas. Usuario y Administrador.</summary>
    [HttpGet("yo")]
    [Authorize]
    [ProducesResponseType<UsuarioDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UsuarioDto>> Yo() =>
        Ok(await auth.ObtenerPerfilAsync(User.ObtenerId()));

    /// <summary>"¿Olvidaste tu contraseña?", paso 1: manda un código de 6 dígitos al correo. Público.</summary>
    /// <remarks>
    /// Siempre responde 204, exista o no la cuenta, para no revelar qué correos están registrados.
    /// El código vence en 15 minutos; si se pide otro antes de 1 minuto, no se manda.
    /// </remarks>
    [HttpPost("recuperar")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Recuperar(SolicitarRecuperacionRequest request)
    {
        await auth.SolicitarRecuperacionAsync(request);
        return NoContent();
    }

    /// <summary>"¿Olvidaste tu contraseña?", paso 2: cambia la contraseña con el código del correo. Público.</summary>
    /// <response code="400">El código no es válido, venció o ya se intentó 5 veces; o la contraseña tiene menos de 8 caracteres.</response>
    [HttpPost("restablecer")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Restablecer(RestablecerContrasenaRequest request)
    {
        await auth.RestablecerContrasenaAsync(request);
        return NoContent();
    }
}
