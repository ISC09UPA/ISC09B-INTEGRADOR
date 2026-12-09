using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Domain.Logica;

public class ParametrosSemaforo
{
    public int VerdeFijoSegundos { get; set; } = 30;      // modo fijo: mismo tiempo para las dos fases
    public int VerdeMinimoSegundos { get; set; } = 10;
    public int VerdeMaximoSegundos { get; set; } = 60;
    public double SegundosPorVehiculo { get; set; } = 2.0; // tiempo que tarda en pasar un vehículo
    public int CapacidadCarril { get; set; } = 20;        // vehículos que llenan un carril de la maqueta
}

public readonly record struct DemandaCarril(FaseSemaforo Fase, int EnCola, int IndiceCongestion);

public readonly record struct PlanSemaforo(
    int VerdeNorteSur,
    int VerdeEsteOeste,
    FaseSemaforo FaseRecomendada,
    double DemandaNorteSur,
    double DemandaEsteOeste,
    string Explicacion);

// ALGORITMO ADAPTATIVO:
// reparte el tiempo de verde entre las dos fases según
//   - la congestión actual de cada fase (fusión IR + cámara), y
//   - la tendencia prevista (si el tráfico de esa calle va subiendo, recibe un poco más de verde).
// En modo fijo ambas fases reciben el mismo tiempo, para poder comparar el desempeño.
public static class AlgoritmoAdaptativo
{
    public static PlanSemaforo PlanFijo(ParametrosSemaforo p) =>
        new(p.VerdeFijoSegundos, p.VerdeFijoSegundos, FaseSemaforo.NorteSur, 0, 0,
            $"Modo fijo: {p.VerdeFijoSegundos} s por fase");

    /// <param name="tendenciaNorteSur">factor de tendencia (1 = estable, &gt;1 subiendo, &lt;1 bajando)</param>
    public static PlanSemaforo Calcular(
        IEnumerable<DemandaCarril> carriles,
        double tendenciaNorteSur,
        double tendenciaEsteOeste,
        ParametrosSemaforo p)
    {
        var lista = carriles.ToList();

        double Demanda(FaseSemaforo fase, double tendencia)
        {
            var del = lista.Where(c => c.Fase == fase).ToList();
            // 1 punto mínimo para que una calle vacía no se quede con 0
            var baseDemanda = del.Sum(c => c.IndiceCongestion) + 1;
            return baseDemanda * Math.Clamp(tendencia, 0.7, 1.3);
        }

        var dNS = Demanda(FaseSemaforo.NorteSur, tendenciaNorteSur);
        var dEO = Demanda(FaseSemaforo.EsteOeste, tendenciaEsteOeste);

        // Ciclo de verde total: más vehículos en cola => ciclo más largo
        var totalEnCola = lista.Sum(c => Math.Max(0, c.EnCola));
        var minimoCiclo = p.VerdeMinimoSegundos * 2;
        var maximoCiclo = p.VerdeMaximoSegundos * 2;
        var ciclo = (int)Math.Round(Math.Clamp(minimoCiclo + totalEnCola * p.SegundosPorVehiculo, minimoCiclo, maximoCiclo));

        var repartible = ciclo - minimoCiclo;
        var verdeNS = p.VerdeMinimoSegundos + (int)Math.Round(repartible * dNS / (dNS + dEO));
        verdeNS = Math.Clamp(verdeNS, p.VerdeMinimoSegundos, p.VerdeMaximoSegundos);
        var verdeEO = Math.Clamp(ciclo - verdeNS, p.VerdeMinimoSegundos, p.VerdeMaximoSegundos);

        var fase = dNS >= dEO ? FaseSemaforo.NorteSur : FaseSemaforo.EsteOeste;
        var explicacion =
            $"Demanda N–S {dNS:0} vs E–O {dEO:0} (tendencia {tendenciaNorteSur:0.00}/{tendenciaEsteOeste:0.00}); " +
            $"ciclo {ciclo} s con {totalEnCola} vehículos en cola";

        return new PlanSemaforo(verdeNS, verdeEO, fase, Math.Round(dNS, 1), Math.Round(dEO, 1), explicacion);
    }

    /// Factor de tendencia a partir de los vehículos por hora más recientes (de la más vieja a la más nueva).
    /// Usa la pendiente de una recta (mínimos cuadrados) relativa al promedio.
    public static double FactorTendencia(IReadOnlyList<int> vehiculosPorHora)
    {
        if (vehiculosPorHora.Count < 2) return 1.0;
        var pendiente = Pendiente(vehiculosPorHora.Select(v => (double)v).ToList());
        var promedio = vehiculosPorHora.Average();
        if (promedio <= 0) return 1.0;
        return Math.Clamp(1.0 + pendiente / promedio, 0.7, 1.3);
    }

    public static double Pendiente(IReadOnlyList<double> y)
    {
        int n = y.Count;
        if (n < 2) return 0;
        double mx = (n - 1) / 2.0, my = y.Average();
        double num = 0, den = 0;
        for (int i = 0; i < n; i++)
        {
            num += (i - mx) * (y[i] - my);
            den += (i - mx) * (i - mx);
        }
        return den == 0 ? 0 : num / den;
    }

    // ¿Vale la pena mandar el plan a la Raspberry? (evita mandar un comando en cada lectura)
    public static bool CambioSignificativo(int verdeNSActual, int verdeEOActual, PlanSemaforo nuevo, int toleranciaSegundos = 3) =>
        Math.Abs(verdeNSActual - nuevo.VerdeNorteSur) >= toleranciaSegundos ||
        Math.Abs(verdeEOActual - nuevo.VerdeEsteOeste) >= toleranciaSegundos;
}
