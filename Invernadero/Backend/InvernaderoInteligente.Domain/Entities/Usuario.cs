namespace InvernaderoInteligente.Domain.Entities;

public class Usuario
{
    public int id_Usuario { get; set; }
    public string correo { get; set; } = string.Empty;
    public string contrasena { get; set; } = string.Empty;
    public string nombre { get; set; } = string.Empty;
    public string rol { get; set; } = Roles.Usuario;
    public DateTime fecha_Registro { get; set; }
}

/// <summary>Roles admitidos por la aplicación. Deben coincidir con el claim del JWT.</summary>
public static class Roles
{
    public const string Usuario = "Usuario";
    public const string Administrador = "Administrador";
}
