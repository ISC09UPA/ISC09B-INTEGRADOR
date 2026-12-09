using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Application.DTOs;

public class ReporteDto
{
    public int Id { get; set; }
    public string Folio { get; set; } = string.Empty;
    public string Tipo { get; set; } = string.Empty;            // VehiculoMalEstacionado | Accidente | Obstruccion
    public string TipoIncidente { get; set; } = string.Empty;   // texto para mostrar
    public string Clasificacion { get; set; } = string.Empty;
    public int Confianza { get; set; }
    public string Comentario { get; set; } = string.Empty;
    public string? FotoUrl { get; set; }
    public string Hora { get; set; } = string.Empty;
    public string FechaTexto { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
    public string Estado { get; set; } = string.Empty;          // Abierto | EnRevision | Atendido | Descartado
    public string EstadoTexto { get; set; } = string.Empty;
    public bool Atendido { get; set; }
    public string Usuario { get; set; } = string.Empty;
    public string Ubicacion { get; set; } = string.Empty;
}

// El usuario se toma del token (no se acepta en el cuerpo)
public class CrearReporteDto
{
    public TipoIncidente TipoIncidente { get; set; }
    public string? Clasificacion { get; set; }
    public int Confianza { get; set; }
    public string? Comentario { get; set; }
    public string FotoUrl { get; set; } = string.Empty;     // "fotoRef" que regresó /Reportes/clasificar
}

public class CambiarEstadoReporteDto
{
    public EstadoIncidente Estado { get; set; }
}

public class ClasificacionDto
{
    public string Tipo { get; set; } = string.Empty;
    public int Confianza { get; set; }
    public bool EsVehiculo { get; set; }
    public List<string> Etiquetas { get; set; } = new();
    public string FotoUrl { get; set; } = string.Empty;       // referencia para mandar en POST /Reportes
    public string? FotoVistaUrl { get; set; }                 // URL para mostrar la foto
    public string Motor { get; set; } = string.Empty;         // "Azure Computer Vision" o "Simulado"
}
