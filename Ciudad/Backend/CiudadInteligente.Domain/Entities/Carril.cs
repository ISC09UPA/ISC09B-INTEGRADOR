using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Domain.Entities;

public class Carril
{
    public int Id { get; set; }
    public int CruceId { get; set; }
    public Cruce? Cruce { get; set; }

    // Número que manda la Raspberry en la columna Carril de Eventos (1 Norte, 2 Sur, 3 Este, 4 Oeste)
    public byte Numero { get; set; }
    public string Nombre { get; set; } = string.Empty;

    // Fase en la que este carril tiene luz verde (Norte/Sur -> NorteSur, Este/Oeste -> EsteOeste)
    public FaseSemaforo Fase { get; set; }

    // Estado actual (se actualiza con cada evento de la Raspberry)
    public int EnCola { get; set; }              // vehículos esperando (sensores infrarrojos)
    public int EsperaSegundos { get; set; }      // espera en luz roja del último vehículo que pasó
    public int Densidad { get; set; }            // 0 - 100, estimada por la cámara (visión artificial)
    public DateTime? DensidadActualizadaEn { get; set; }   // si es vieja, la cámara se considera sin dato
    public int IndiceCongestion { get; set; }    // 0 - 100, fusión de sensores IR + cámara
    public bool SensoresEnDesacuerdo { get; set; }
    public DateTime ActualizadoEn { get; set; } = DateTime.UtcNow;
}
