using Microsoft.EntityFrameworkCore;
using ProyectoInteligente.Application.Common.Interfaces;

namespace ProyectoInteligente.API;

public static class Estadisticas
{
    // minutes between two moments, only when both exist and the order makes sense
    public static double? Minutos(DateTime? desde, DateTime? hasta) =>
        desde != null && hasta != null && hasta > desde && (hasta - desde).Value.TotalHours < 24
            ? (hasta - desde).Value.TotalMinutes
            : null;

    // average consultation length from the last 30 days; the default holds until there is data
    public static async Task<double> ConsultaPromedioAsync(IAppDbContext db, CancellationToken ct, double porDefecto = 15)
    {
        var desde = DateTime.UtcNow.AddDays(-30);
        var filas = await db.Turnos.AsNoTracking().Where(t => t.LlegadaEn >= desde)
            .Select(t => new { t.InicioConsulta, t.FinConsulta }).ToListAsync(ct);
        var minutos = filas.Select(f => Minutos(f.InicioConsulta, f.FinConsulta)).OfType<double>().ToList();
        return minutos.Count == 0 ? porDefecto : minutos.Average();
    }
}
