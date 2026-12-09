using System.Security.Cryptography;
using System.Text;

namespace CiudadInteligente.Application.Seguridad;

// Contraseñas con PBKDF2-SHA256, sal aleatoria por usuario y 100,000 iteraciones.
// Formato guardado: PBKDF2$<iteraciones>$<sal base64>$<hash base64>
// La comparación es en tiempo constante (evita ataques de tiempo).
public static class ContrasenaHasher
{
    private const int Iteraciones = 100_000;
    private const int BytesSal = 16;
    private const int BytesHash = 32;
    private const string Prefijo = "PBKDF2";

    public static string Hash(string contrasena)
    {
        var sal = RandomNumberGenerator.GetBytes(BytesSal);
        var hash = Rfc2898DeriveBytes.Pbkdf2(contrasena, sal, Iteraciones, HashAlgorithmName.SHA256, BytesHash);
        return $"{Prefijo}${Iteraciones}${Convert.ToBase64String(sal)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verificar(string contrasena, string guardado)
    {
        if (string.IsNullOrEmpty(guardado)) return false;

        var partes = guardado.Split('$');
        if (partes.Length == 4 && partes[0] == Prefijo && int.TryParse(partes[1], out var iteraciones))
        {
            try
            {
                var sal = Convert.FromBase64String(partes[2]);
                var esperado = Convert.FromBase64String(partes[3]);
                var calculado = Rfc2898DeriveBytes.Pbkdf2(contrasena, sal, iteraciones, HashAlgorithmName.SHA256, esperado.Length);
                return CryptographicOperations.FixedTimeEquals(calculado, esperado);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        // Compatibilidad con el hash anterior (SHA-256 sin sal) de bases creadas con la versión previa
        var legado = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("CruceSmart:" + contrasena)));
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(legado), Encoding.UTF8.GetBytes(guardado));
    }

    // true si el hash es del formato viejo y conviene regenerarlo al iniciar sesión
    public static bool NecesitaActualizar(string guardado) => !guardado.StartsWith(Prefijo + "$");

    // Reglas mínimas de contraseña
    public static string? ValidarFortaleza(string contrasena)
    {
        if (string.IsNullOrWhiteSpace(contrasena) || contrasena.Length < 8)
            return "La contraseña debe tener al menos 8 caracteres";
        if (contrasena.Length > 128)
            return "La contraseña es demasiado larga";
        if (!contrasena.Any(char.IsLetter) || !contrasena.Any(char.IsDigit))
            return "La contraseña debe combinar letras y números";
        return null;
    }
}
