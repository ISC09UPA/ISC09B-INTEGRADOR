using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Application.DTOs;

public class CarrilDto
{
    public int Numero { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public int Vehiculos { get; set; }                      // en cola (sensores IR)
    public int EsperaSegundos { get; set; }
    public string Espera { get; set; } = string.Empty;      // "2:40"
    public string Semaforo { get; set; } = "red";           // red | green
    public int Densidad { get; set; }                       // cámara
    public string NivelDensidad { get; set; } = string.Empty; // Alta | Media | Baja (del índice fusionado)
    public int IndiceCongestion { get; set; }               // fusión IR + cámara
    public bool SensoresEnDesacuerdo { get; set; }
}

public class EstadoCruceDto
{
    public string Nombre { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public bool Adaptativo { get; set; }
    public string Fase { get; set; } = string.Empty;        // NorteSur | EsteOeste
    public bool Emergencia { get; set; }
    public int TiempoVerdeSegundos { get; set; }            // verde de la fase activa
    public int TiempoVerdeNorteSur { get; set; }
    public int TiempoVerdeEsteOeste { get; set; }
    public bool PeatonalSolicitado { get; set; }
    public int? PeatonalHaceSegundos { get; set; }
    public string? AlertaTitulo { get; set; }
    public string? AlertaDetalle { get; set; }

    public bool DispositivoEnLinea { get; set; }
    public int? UltimaTelemetriaHaceSegundos { get; set; }
    public int ComandosPendientes { get; set; }
    public DateTime ActualizadoEn { get; set; }

    public List<CarrilDto> Carriles { get; set; } = new();
}

public class CambiarModoDto
{
    public bool Adaptativo { get; set; }
}

public class ForzarFaseDto
{
    public FaseSemaforo Fase { get; set; }
}

public class EmergenciaDto
{
    public bool Activa { get; set; }
    public FaseSemaforo Fase { get; set; }
}

// Vista del ciudadano
public class TraficoDto
{
    public string Estado { get; set; } = string.Empty;
    public string Color { get; set; } = "green";
    public string Hora { get; set; } = string.Empty;
    public bool Emergencia { get; set; }
    public List<CarrilDto> Carriles { get; set; } = new();
}

// Pantalla "Cámara" del administrador
public class CamaraDto
{
    public bool Disponible { get; set; }
    public string? Url { get; set; }
    public string? Hora { get; set; }
    public int? HaceSegundos { get; set; }
    public bool DispositivoEnLinea { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public List<CarrilDto> Carriles { get; set; } = new();
}

public class ComandoDto
{
    public int Id { get; set; }
    public string Tipo { get; set; } = string.Empty;        // cambio_modo | fase_manual | emergencia | plan_adaptativo
    public string Datos { get; set; } = "{}";
    public string Estado { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
}
