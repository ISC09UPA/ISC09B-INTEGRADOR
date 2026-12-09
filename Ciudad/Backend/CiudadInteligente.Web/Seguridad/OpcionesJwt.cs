using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace CiudadInteligente.Web.Seguridad;

// La clave JWT se configura con la variable de entorno JWT_KEY (mínimo 32 caracteres).
// Los microservicios de usuarios y de alertas deben tener LA MISMA clave:
// usuarios firma el token y alertas lo valida.
public class OpcionesJwt
{
    public const string ClaveDesarrollo = "clave-solo-para-desarrollo-local-cambiar-en-azure-2026";

    public string Clave { get; init; } = ClaveDesarrollo;
    public string Emisor { get; init; } = "CruceSmart";
    public string Audiencia { get; init; } = "CruceSmartApp";
    public int HorasValidez { get; init; } = 12;
    public bool UsaClaveDesarrollo => Clave == ClaveDesarrollo;

    public SymmetricSecurityKey LlaveFirma => new(Encoding.UTF8.GetBytes(Clave));

    public static OpcionesJwt Desde(IConfiguration c, bool esDesarrollo)
    {
        var clave = c["JWT_KEY"] ?? c["Jwt:Clave"];
        if (string.IsNullOrWhiteSpace(clave))
        {
            if (!esDesarrollo)
                throw new InvalidOperationException(
                    "Falta la variable de entorno JWT_KEY (mínimo 32 caracteres). Configúrala en el App Service.");
            clave = ClaveDesarrollo;
        }
        if (clave.Length < 32)
            throw new InvalidOperationException("JWT_KEY debe tener al menos 32 caracteres.");

        return new OpcionesJwt
        {
            Clave = clave,
            Emisor = c["Jwt:Emisor"] ?? "CruceSmart",
            Audiencia = c["Jwt:Audiencia"] ?? "CruceSmartApp",
            HorasValidez = int.TryParse(c["Jwt:HorasValidez"], out var h) ? h : 12
        };
    }
}
