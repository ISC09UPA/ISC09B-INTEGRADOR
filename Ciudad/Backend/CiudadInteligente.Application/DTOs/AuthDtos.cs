namespace CiudadInteligente.Application.DTOs;

public class LoginRequestDto
{
    public string Correo { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string Rol { get; set; } = string.Empty;     // "admin" | "ciudadano" (el que eligió en la app)
}

// Registro público: solo crea cuentas de ciudadano
public class RegistroDto
{
    public string Nombre { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public class UsuarioDto
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;
    public string Rol { get; set; } = string.Empty;     // "admin" | "ciudadano"
    public string Detalle { get; set; } = string.Empty;
}

// Respuesta del login: token JWT + datos del usuario
public class SesionDto
{
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiraEn { get; set; }
    public UsuarioDto Usuario { get; set; } = new();
}

public class ResultadoAuth
{
    public bool Exito { get; init; }
    public string? Error { get; init; }
    public SesionDto? Sesion { get; init; }

    public static ResultadoAuth Ok(SesionDto sesion) => new() { Exito = true, Sesion = sesion };
    public static ResultadoAuth Falla(string error) => new() { Exito = false, Error = error };
}
