namespace CiudadInteligente.Application.DTOs;

public class FlujoDto
{
    public int Total { get; set; }
    public double Variacion { get; set; }                     // % contra las 24 h anteriores
    public string HoraPico { get; set; } = string.Empty;
    public double PromedioPorHora { get; set; }
    public List<string> Etiquetas { get; set; } = new();
    public List<int> Valores { get; set; } = new();
    public List<CarrilTotalDto> PorCarril { get; set; } = new();
}

public class CarrilTotalDto
{
    public string Nombre { get; set; } = string.Empty;
    public int Vehiculos { get; set; }
    public int Porcentaje { get; set; }
}

public class PrediccionHoraDto
{
    public string Hora { get; set; } = string.Empty;
    public int Porcentaje { get; set; }
    public int VehiculosEstimados { get; set; }
    public string Color { get; set; } = "green";
}

public class PrediccionDto
{
    public string Nivel { get; set; } = string.Empty;
    public int Porcentaje { get; set; }
    public string Color { get; set; } = "green";
    public string MejorMomento { get; set; } = string.Empty;
    public string Ahorro { get; set; } = string.Empty;
    public string Metodo { get; set; } = string.Empty;
    public List<PrediccionHoraDto> Horas { get; set; } = new();
}

public class ComparativoDto
{
    public int MejoraPorcentaje { get; set; }
    public int EsperaPromedioFijo { get; set; }
    public int EsperaPromedioAdaptativo { get; set; }
    public int VehiculosFijo { get; set; }
    public int VehiculosAdaptativo { get; set; }
    public int HorasFijo { get; set; }
    public int HorasAdaptativo { get; set; }
    public List<string> Etiquetas { get; set; } = new();
    public List<int> EsperaFijo { get; set; } = new();          // segundos promedio por carril
    public List<int> EsperaAdaptativo { get; set; } = new();
}

// "Relación entre tráfico": cómo se relaciona el volumen con la espera
// y cómo se reparte el tráfico entre calles.
public class RelacionDto
{
    public double Correlacion { get; set; }                     // Pearson: vehículos/hora vs espera promedio
    public string Interpretacion { get; set; } = string.Empty;
    public double SegundosExtraPor10Vehiculos { get; set; }      // pendiente de la recta
    public List<string> Etiquetas { get; set; } = new();
    public List<int> NorteSur { get; set; } = new();             // vehículos por hora
    public List<int> EsteOeste { get; set; } = new();
    public List<int> EsperaPromedio { get; set; } = new();       // segundos por hora
    public List<CarrilTotalDto> Reparto { get; set; } = new();
    public string CalleDominante { get; set; } = string.Empty;
}
