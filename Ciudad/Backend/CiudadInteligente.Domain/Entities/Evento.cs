namespace CiudadInteligente.Domain.Entities;

// Tabla Eventos (cruce_db): histórico crudo de lo que reporta la Raspberry.
// Tipo: llegada, paso, fase, boton_peatonal, cambio_modo, lectura, comando_confirmado
public class Evento
{
    public long Id { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
    public string Tipo { get; set; } = string.Empty;
    public byte? Carril { get; set; }
    public string? Modo { get; set; }        // fijo | adaptativo
    public string? Fase { get; set; }        // NorteSur | EsteOeste
    public int? EnCola { get; set; }
    public decimal? EsperaSeg { get; set; }
    public int? Densidad { get; set; }       // cámara, 0 - 100
    public int? Vehiculos { get; set; }      // vehículos contados en una lectura agregada
}
