using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Domain.Entities;

// Tabla Alertas (cruce_db): Id, Fecha, Tipo, Carril, Mensaje, Atendida (+ Titulo, Severidad, Notificada)
public class Alerta
{
    public int Id { get; set; }
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    public TipoAlerta Tipo { get; set; }
    public SeveridadAlerta Severidad { get; set; }
    public byte? Carril { get; set; }
    public string Titulo { get; set; } = string.Empty;
    public string Detalle { get; set; } = string.Empty;   // columna Mensaje
    public bool Atendida { get; set; }
    public bool Notificada { get; set; }                  // ya se mandó la notificación push
}
