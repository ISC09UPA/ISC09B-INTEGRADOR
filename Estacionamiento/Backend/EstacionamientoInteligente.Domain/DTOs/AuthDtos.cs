using System.ComponentModel.DataAnnotations;
using EstacionamientoInteligente.Domain.Enums;

namespace EstacionamientoInteligente.Domain.DTOs;

/// <param name="Rol">El rol que eligió en el selector del login. Debe coincidir con el de su cuenta.</param>
public sealed record LoginRequest(
    [Required, EmailAddress] string Correo,
    [Required] string Contrasena,
    RolUsuario Rol);

public sealed record RegistroRequest(
    [Required, StringLength(100)] string Nombre,
    [Required, EmailAddress] string Correo,
    [Required, MinLength(8)] string Contrasena);

/// <summary>"¿Olvidaste tu contraseña?", paso 1: manda un código de 6 dígitos al correo.</summary>
public sealed record SolicitarRecuperacionRequest([Required, EmailAddress] string Correo);

/// <summary>"¿Olvidaste tu contraseña?", paso 2: el código que llegó por correo y la contraseña nueva.</summary>
public sealed record RestablecerContrasenaRequest(
    [Required, EmailAddress] string Correo,
    [Required, StringLength(6, MinimumLength = 6)] string Codigo,
    [Required, MinLength(8)] string NuevaContrasena);

public sealed record TokenResponse(string Token, DateTime Expira, UsuarioDto Usuario);

public sealed record UsuarioDto(
    Guid Id,
    string Nombre,
    string Correo,
    RolUsuario Rol,
    IReadOnlyList<string> Placas);
