using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Domain.Entities;

// Reporte ciudadano con foto. Tabla Incidentes (cruce_db):
// Id, Fecha, UsuarioId, TipoIncidente, TipoVehiculo, Confianza, UrlFoto, Descripcion, Estado
public class Reporte
{
    public int Id { get; set; }
    public DateTime Fecha { get; set; } = DateTime.UtcNow;

    public int UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }

    public TipoIncidente TipoIncidente { get; set; }
    public string? Clasificacion { get; set; }          // columna TipoVehiculo (lo clasifica Computer Vision)
    public decimal? Confianza { get; set; }              // 0 - 100
    public string FotoRef { get; set; } = string.Empty;  // columna UrlFoto (nombre del blob; la URL con SAS se genera al leer)
    public string? Comentario { get; set; }              // columna Descripcion
    public EstadoIncidente Estado { get; set; } = EstadoIncidente.Abierto;
    public DateTime? AtendidoEn { get; set; }

    // El folio no se guarda: se calcula con el Id (sin riesgo de folios repetidos)
    public string Folio => $"#CS-{2800 + Id}";
}
