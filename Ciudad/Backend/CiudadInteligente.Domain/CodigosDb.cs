using System.Text;
using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Domain;

// Convierte un enum a su código de texto en la base de datos y de regreso.
// Regla general: PascalCase -> snake_case en minúsculas (EnRevision -> en_revision).
// Excepciones para respetar el script original de cruce_db (CHECK constraints).
public static class CodigosDb
{
    private static readonly Dictionary<Enum, string> Excepciones = new()
    {
        [TipoIncidente.VehiculoMalEstacionado] = "mal_estacionado",
    };

    public static string ACodigo<TEnum>(TEnum valor) where TEnum : struct, Enum
    {
        if (Excepciones.TryGetValue(valor, out var codigo)) return codigo;
        return SnakeCase(valor.ToString());
    }

    public static TEnum DeCodigo<TEnum>(string codigo) where TEnum : struct, Enum
    {
        if (TryDeCodigo<TEnum>(codigo, out var valor)) return valor;
        throw new ArgumentException($"Código '{codigo}' no válido para {typeof(TEnum).Name}");
    }

    public static bool TryDeCodigo<TEnum>(string? codigo, out TEnum valor) where TEnum : struct, Enum
    {
        valor = default;
        if (string.IsNullOrWhiteSpace(codigo)) return false;
        var limpio = codigo.Trim();

        foreach (var v in Enum.GetValues<TEnum>())
        {
            if (string.Equals(ACodigo(v), limpio, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(v.ToString(), limpio, StringComparison.OrdinalIgnoreCase))
            {
                valor = v;
                return true;
            }
        }
        return false;
    }

    public static string SnakeCase(string texto)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < texto.Length; i++)
        {
            var c = texto[i];
            if (char.IsUpper(c) && i > 0) sb.Append('_');
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}
