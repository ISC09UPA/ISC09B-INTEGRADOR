using System.Security.Claims;

namespace CiudadInteligente.Web.Seguridad;

public static class Claims
{
    public const string UsuarioId = "sub";
    public const string Rol = "role";
    public const string Nombre = "name";
    public const string Correo = "email";

    public const string PoliticaAdmin = "admin";

    public static int UsuarioIdDe(this ClaimsPrincipal usuario) =>
        int.TryParse(usuario.FindFirst(UsuarioId)?.Value, out var id) ? id : 0;

    public static string RolDe(this ClaimsPrincipal usuario) => usuario.FindFirst(Rol)?.Value ?? string.Empty;

    public static bool EsAdmin(this ClaimsPrincipal usuario) => usuario.RolDe() == "admin";
}
