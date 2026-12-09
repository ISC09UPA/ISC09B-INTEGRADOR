using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Domain.Entities;

// Tabla ConteoHora (cruce_db): vehículos y espera promedio por hora, carril y modo.
// Es la base del flujo por hora, la predicción y el comparativo fijo contra adaptativo.
// Único por (Hora, Carril, Modo).
public class ConteoHora
{
    public int Id { get; set; }
    public DateTime Hora { get; set; }             // UTC redondeada a la hora
    public byte Carril { get; set; }
    public ModoSemaforo Modo { get; set; }
    public int Vehiculos { get; set; }
    public decimal? EsperaPromedioSeg { get; set; }
    public int MuestrasEspera { get; set; }        // para recalcular el promedio sin releer los eventos
    public decimal? DensidadPromedio { get; set; }
    public int MuestrasDensidad { get; set; }

    public static DateTime RedondearHora(DateTime fechaUtc) =>
        new(fechaUtc.Year, fechaUtc.Month, fechaUtc.Day, fechaUtc.Hour, 0, 0, DateTimeKind.Utc);

    // Promedio incremental: nuevo = (promedio * n + valor * peso) / (n + peso)
    public void RegistrarEspera(decimal segundos, int peso = 1)
    {
        if (peso <= 0) peso = 1;
        var actual = EsperaPromedioSeg ?? 0;
        EsperaPromedioSeg = Math.Round((actual * MuestrasEspera + segundos * peso) / (MuestrasEspera + peso), 2);
        MuestrasEspera += peso;
    }

    public void RegistrarDensidad(int densidad)
    {
        var actual = DensidadPromedio ?? 0;
        DensidadPromedio = Math.Round((actual * MuestrasDensidad + densidad) / (MuestrasDensidad + 1), 2);
        MuestrasDensidad += 1;
    }
}
