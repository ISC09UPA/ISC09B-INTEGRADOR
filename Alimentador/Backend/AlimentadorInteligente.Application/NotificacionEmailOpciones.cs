using AlimentadorInteligente.Domain.Enums;

namespace AlimentadorInteligente.Application;

/// <summary>
/// Tipos de alerta que además se avisan por correo (sección "Email"). Vive en Application para que
/// AlertaService decida sin depender de Infrastructure, igual que <see cref="AdminOpciones"/>.
/// </summary>
public class NotificacionEmailOpciones
{
    public const string Seccion = "Email";

    /// <summary>Nombres de TipoAlerta que generan correo; por omisión, los cinco del contrato (sección 8.3).</summary>
    public List<string> TiposImportantes { get; set; } =
        [nameof(TipoAlerta.NoHaComido), nameof(TipoAlerta.Atasco), nameof(TipoAlerta.TolvaBaja),
         nameof(TipoAlerta.AlimentadorSinConexion), nameof(TipoAlerta.GatewaySinConexion)];

    /// <summary>Los nombres configurados que corresponden a un TipoAlerta; un nombre desconocido se ignora.</summary>
    public HashSet<TipoAlerta> Importantes => TiposImportantes.Select(TipoDe).OfType<TipoAlerta>().ToHashSet();

    public bool EsImportante(TipoAlerta tipo) => Importantes.Contains(tipo);

    private static TipoAlerta? TipoDe(string? nombre)
        => Enum.TryParse<TipoAlerta>(nombre?.Trim(), ignoreCase: true, out var tipo) ? tipo : null;
}
