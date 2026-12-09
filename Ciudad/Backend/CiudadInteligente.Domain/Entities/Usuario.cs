using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Domain.Entities;

// Tabla Usuarios (cruce_db): Id, Email, PasswordHash, Nombre, Rol, CreadoEn (+ Detalle)
public class Usuario
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;          // columna Email
    public string PasswordHash { get; set; } = string.Empty;    // PBKDF2 con sal
    public RolUsuario Rol { get; set; }
    public string? Detalle { get; set; }                         // ej. "Centro de Control · Operador 04"
    public DateTime CreadoEn { get; set; } = DateTime.UtcNow;
}
