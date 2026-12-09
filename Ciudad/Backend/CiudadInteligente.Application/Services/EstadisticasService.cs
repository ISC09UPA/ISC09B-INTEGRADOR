using CiudadInteligente.Application.DTOs;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Application.Mappings;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Domain.Enums;
using CiudadInteligente.Domain.Logica;

namespace CiudadInteligente.Application.Services;

// Estadísticas a partir de la tabla ConteoHora (ya agregada por hora, carril y modo),
// así las consultas son rápidas aunque Eventos tenga miles de filas.
public class EstadisticasService : IEstadisticasService
{
    private readonly IConteoHoraRepository _conteos;
    private readonly ICruceRepository _cruces;
    private readonly IReloj _reloj;
    private readonly OpcionesCiudad _opciones;

    public EstadisticasService(IConteoHoraRepository conteos, ICruceRepository cruces, IReloj reloj, OpcionesCiudad opciones)
    {
        _conteos = conteos;
        _cruces = cruces;
        _reloj = reloj;
        _opciones = opciones;
    }

    // Flujo vehicular por hora (últimas 12 h en la gráfica) y comparación 24 h contra las 24 h anteriores
    public async Task<FlujoDto> ObtenerFlujoAsync()
    {
        var ahora = _reloj.AhoraUtc;
        var horaActual = ConteoHora.RedondearHora(ahora);
        var conteos = await _conteos.ObtenerDesdeAsync(horaActual.AddHours(-47));
        var cruce = await _cruces.ObtenerAsync();

        var desde24 = horaActual.AddHours(-23);
        var ultimas = conteos.Where(c => c.Hora >= desde24).ToList();
        var previas = conteos.Where(c => c.Hora < desde24).ToList();

        var total = ultimas.Sum(c => c.Vehiculos);
        var totalPrevio = previas.Sum(c => c.Vehiculos);
        double variacion = totalPrevio > 0 ? Math.Round((total - totalPrevio) * 100.0 / totalPrevio, 1) : 0;

        var porHora = SerieHoras(ultimas, desde24, 24);
        var grafica = porHora.TakeLast(12).ToList();

        var horaPico = "Sin datos todavía";
        if (porHora.Any(h => h.Total > 0))
        {
            var pico = porHora.OrderByDescending(h => h.Total).First();
            var inicio = _reloj.ALocal(pico.Hora);
            horaPico = $"{inicio:HH}:00–{inicio.AddHours(1):HH}:00 · {pico.Total} vehículos/h";
        }

        return new FlujoDto
        {
            Total = total,
            Variacion = variacion,
            HoraPico = horaPico,
            PromedioPorHora = Math.Round(total / 24.0, 1),
            Etiquetas = grafica.Select(h => $"{_reloj.ALocal(h.Hora):HH}h").ToList(),
            Valores = grafica.Select(h => h.Total).ToList(),
            PorCarril = Reparto(ultimas, cruce)
        };
    }

    // Predicción de congestión para las próximas horas combinando:
    //  - tendencia de las últimas 3 horas (recta por mínimos cuadrados), y
    //  - el promedio histórico de esa misma hora en los últimos 7 días (patrón diario).
    public async Task<PrediccionDto> ObtenerPrediccionAsync()
    {
        var ahora = _reloj.AhoraUtc;
        var horaActual = ConteoHora.RedondearHora(ahora);
        var conteos = await _conteos.ObtenerDesdeAsync(horaActual.AddDays(-7));
        var capacidad = Math.Max(1, _opciones.CapacidadVehiculosHora);

        // Últimas 3 horas completas + la actual escalada a 60 minutos
        var minutos = Math.Max(1, (ahora - horaActual).TotalMinutes);
        var recientes = new List<double>();
        for (int k = 3; k >= 0; k--)
        {
            var hora = horaActual.AddHours(-k);
            double total = conteos.Where(c => c.Hora == hora).Sum(c => c.Vehiculos);
            if (k == 0)
            {
                if (minutos < 10) continue;          // la hora acaba de empezar
                total = total * 60 / minutos;
            }
            recientes.Add(total);
        }
        var actual = recientes.Count > 0 ? recientes[^1] : 0;
        var pendiente = AlgoritmoAdaptativo.Pendiente(recientes);

        // Patrón histórico por hora del día (en días anteriores)
        double? Historico(DateTime horaUtc)
        {
            var valores = conteos
                .Where(c => c.Hora.Hour == horaUtc.Hour && c.Hora < horaActual.AddHours(-12))
                .GroupBy(c => c.Hora)
                .Select(g => (double)g.Sum(c => c.Vehiculos))
                .ToList();
            return valores.Count == 0 ? null : valores.Average();
        }

        var horas = new List<PrediccionHoraDto>();
        var usaHistorico = false;
        for (int k = 0; k <= 3; k++)
        {
            var hora = horaActual.AddHours(k);
            var porTendencia = Math.Max(0, actual + pendiente * k);
            var historico = Historico(hora);
            double estimado;
            if (k == 0) estimado = actual;
            else if (historico.HasValue)
            {
                usaHistorico = true;
                estimado = 0.5 * porTendencia + 0.5 * historico.Value;
            }
            else estimado = porTendencia;

            var pct = (int)Math.Clamp(Math.Round(estimado * 100 / capacidad), 0, 100);
            horas.Add(new PrediccionHoraDto
            {
                Hora = k == 0 ? "Ahora" : $"{_reloj.ALocal(hora):HH}:00",
                Porcentaje = pct,
                VehiculosEstimados = (int)Math.Round(estimado),
                Color = Mapeos.ColorPorcentaje(pct)
            });
        }

        var proxima = horas[1];
        var mejor = horas.OrderBy(h => h.Porcentaje).First();
        var ahoraPct = horas[0].Porcentaje;

        string mejorMomento = mejor.Hora == "Ahora" ? "Ahora mismo" : $"Hoy a las {mejor.Hora}";
        string ahorro = (ahoraPct > 0 && mejor.Porcentaje < ahoraPct)
            ? $"Hasta {(int)Math.Round((ahoraPct - mejor.Porcentaje) * 100.0 / ahoraPct)}% menos congestión"
            : "Ahora es buen momento para transitar";

        return new PrediccionDto
        {
            Nivel = proxima.Porcentaje >= 70 ? "Alta" : proxima.Porcentaje >= 40 ? "Moderada" : "Baja",
            Porcentaje = proxima.Porcentaje,
            Color = proxima.Color,
            MejorMomento = mejorMomento,
            Ahorro = ahorro,
            Metodo = usaHistorico
                ? "Tendencia de las últimas horas + patrón histórico de la misma hora"
                : "Tendencia de las últimas horas",
            Horas = horas
        };
    }

    // Tiempo de espera promedio por carril: modo fijo vs. modo adaptativo (últimos 7 días)
    public async Task<ComparativoDto> ObtenerComparativoAsync()
    {
        var conteos = await _conteos.ObtenerDesdeAsync(ConteoHora.RedondearHora(_reloj.AhoraUtc).AddDays(-7));
        var cruce = await _cruces.ObtenerAsync();
        var carriles = cruce.Carriles.OrderBy(c => c.Numero).ToList();

        // Promedio ponderado por número de muestras
        static int Promedio(IEnumerable<ConteoHora> filas)
        {
            var lista = filas.Where(f => f.EsperaPromedioSeg.HasValue && f.MuestrasEspera > 0).ToList();
            var muestras = lista.Sum(f => f.MuestrasEspera);
            return muestras == 0 ? 0 : (int)Math.Round(lista.Sum(f => f.EsperaPromedioSeg!.Value * f.MuestrasEspera) / muestras);
        }

        var fijo = conteos.Where(c => c.Modo == ModoSemaforo.Fijo).ToList();
        var adaptativo = conteos.Where(c => c.Modo == ModoSemaforo.Adaptativo).ToList();
        var promFijo = Promedio(fijo);
        var promAdaptativo = Promedio(adaptativo);

        return new ComparativoDto
        {
            MejoraPorcentaje = (promFijo > 0 && promAdaptativo > 0)
                ? (int)Math.Round((promFijo - promAdaptativo) * 100.0 / promFijo)
                : 0,
            EsperaPromedioFijo = promFijo,
            EsperaPromedioAdaptativo = promAdaptativo,
            VehiculosFijo = fijo.Sum(c => c.Vehiculos),
            VehiculosAdaptativo = adaptativo.Sum(c => c.Vehiculos),
            HorasFijo = fijo.Select(c => c.Hora).Distinct().Count(),
            HorasAdaptativo = adaptativo.Select(c => c.Hora).Distinct().Count(),
            Etiquetas = carriles.Select(c => c.Nombre).ToList(),
            EsperaFijo = carriles.Select(c => Promedio(fijo.Where(f => f.Carril == c.Numero))).ToList(),
            EsperaAdaptativo = carriles.Select(c => Promedio(adaptativo.Where(f => f.Carril == c.Numero))).ToList()
        };
    }

    // Relación entre tráfico: volumen vs espera (correlación) y reparto entre calles (últimas 24 h)
    public async Task<RelacionDto> ObtenerRelacionAsync()
    {
        var horaActual = ConteoHora.RedondearHora(_reloj.AhoraUtc);
        var desde = horaActual.AddHours(-23);
        var conteos = await _conteos.ObtenerDesdeAsync(desde);
        var cruce = await _cruces.ObtenerAsync();

        var ns = cruce.Carriles.Where(c => c.Fase == FaseSemaforo.NorteSur).Select(c => c.Numero).ToHashSet();

        var etiquetas = new List<string>();
        var serieNS = new List<int>();
        var serieEO = new List<int>();
        var serieEspera = new List<int>();
        var puntos = new List<(double X, double Y)>();

        for (int i = 0; i < 24; i++)
        {
            var hora = desde.AddHours(i);
            var filas = conteos.Where(c => c.Hora == hora).ToList();
            var vNS = filas.Where(f => ns.Contains(f.Carril)).Sum(f => f.Vehiculos);
            var vEO = filas.Where(f => !ns.Contains(f.Carril)).Sum(f => f.Vehiculos);
            var conEspera = filas.Where(f => f.EsperaPromedioSeg.HasValue && f.MuestrasEspera > 0).ToList();
            var muestras = conEspera.Sum(f => f.MuestrasEspera);
            var espera = muestras == 0 ? 0 : (double)conEspera.Sum(f => f.EsperaPromedioSeg!.Value * f.MuestrasEspera) / muestras;

            if (i >= 12)        // la gráfica muestra las últimas 12 horas
            {
                etiquetas.Add($"{_reloj.ALocal(hora):HH}h");
                serieNS.Add(vNS);
                serieEO.Add(vEO);
                serieEspera.Add((int)Math.Round(espera));
            }
            if (vNS + vEO > 0 && muestras > 0) puntos.Add((vNS + vEO, espera));
        }

        var r = Pearson(puntos);
        var pendiente = Pendiente(puntos);
        var reparto = Reparto(conteos, cruce);
        var totalNS = conteos.Where(c => ns.Contains(c.Carril)).Sum(c => c.Vehiculos);
        var totalEO = conteos.Where(c => !ns.Contains(c.Carril)).Sum(c => c.Vehiculos);

        string interpretacion = puntos.Count < 3
            ? "Aún no hay suficientes horas con datos para medir la relación."
            : Math.Abs(r) >= 0.7 ? (r > 0
                ? "Relación fuerte: a más vehículos, la espera sube claramente."
                : "Relación inversa fuerte: con más tráfico la espera baja (el algoritmo adaptativo compensa).")
            : Math.Abs(r) >= 0.4 ? "Relación moderada entre el volumen de tráfico y la espera."
            : "Relación débil: la espera depende más del modo del semáforo que del volumen.";

        return new RelacionDto
        {
            Correlacion = Math.Round(r, 2),
            Interpretacion = interpretacion,
            SegundosExtraPor10Vehiculos = Math.Round(pendiente * 10, 1),
            Etiquetas = etiquetas,
            NorteSur = serieNS,
            EsteOeste = serieEO,
            EsperaPromedio = serieEspera,
            Reparto = reparto,
            CalleDominante = totalNS + totalEO == 0 ? "Sin datos"
                : totalNS >= totalEO
                    ? $"Norte–Sur concentra el {Math.Round(totalNS * 100.0 / (totalNS + totalEO))}% del tráfico"
                    : $"Este–Oeste concentra el {Math.Round(totalEO * 100.0 / (totalNS + totalEO))}% del tráfico"
        };
    }

    // ---------------- auxiliares ----------------

    private static List<(DateTime Hora, int Total)> SerieHoras(List<ConteoHora> conteos, DateTime desde, int horas)
    {
        var lista = new List<(DateTime, int)>();
        for (int i = 0; i < horas; i++)
        {
            var hora = desde.AddHours(i);
            lista.Add((hora, conteos.Where(c => c.Hora == hora).Sum(c => c.Vehiculos)));
        }
        return lista;
    }

    private static List<CarrilTotalDto> Reparto(List<ConteoHora> conteos, Cruce cruce)
    {
        var total = Math.Max(1, conteos.Sum(c => c.Vehiculos));
        return cruce.Carriles.OrderBy(c => c.Numero).Select(c =>
        {
            var v = conteos.Where(x => x.Carril == c.Numero).Sum(x => x.Vehiculos);
            return new CarrilTotalDto { Nombre = c.Nombre, Vehiculos = v, Porcentaje = (int)Math.Round(v * 100.0 / total) };
        }).ToList();
    }

    private static double Pearson(List<(double X, double Y)> p)
    {
        if (p.Count < 3) return 0;
        double mx = p.Average(v => v.X), my = p.Average(v => v.Y);
        double sxy = p.Sum(v => (v.X - mx) * (v.Y - my));
        double sxx = p.Sum(v => (v.X - mx) * (v.X - mx));
        double syy = p.Sum(v => (v.Y - my) * (v.Y - my));
        return sxx == 0 || syy == 0 ? 0 : sxy / Math.Sqrt(sxx * syy);
    }

    private static double Pendiente(List<(double X, double Y)> p)
    {
        if (p.Count < 2) return 0;
        double mx = p.Average(v => v.X), my = p.Average(v => v.Y);
        double sxx = p.Sum(v => (v.X - mx) * (v.X - mx));
        return sxx == 0 ? 0 : p.Sum(v => (v.X - mx) * (v.Y - my)) / sxx;
    }
}
