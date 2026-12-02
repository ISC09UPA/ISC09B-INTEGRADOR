using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProyectoInteligente.Application.Common.Interfaces;

namespace ProyectoInteligente.API.Controllers;

public record HoraStat(int Hora, int Muestras, double Promedio, int Maximo);

[ApiController]
[Route("api/v1/admin/stats")]
[Authorize(Roles = "admin")]
public class AnalyticsController(IAppDbContext db) : ControllerBase
{
    // Mexico has no DST now, and the server clock is UTC
    private static int HoraLocal(DateTime utc) => utc.AddHours(-6).Hour;

    private async Task<List<HoraStat>> PorHora(int days, CancellationToken ct)
    {
        var desde = DateTime.UtcNow.AddDays(-Math.Clamp(days, 1, 90));
        var filas = await db.OcupacionesSala.AsNoTracking()
            .Where(o => o.CreadoEn >= desde)
            .Select(o => new { o.CreadoEn, o.Personas }).ToListAsync(ct);

        return Enumerable.Range(0, 24).Select(h =>
        {
            var delHora = filas.Where(f => HoraLocal(f.CreadoEn) == h).ToList();
            return new HoraStat(h, delHora.Count,
                delHora.Count == 0 ? 0 : Math.Round(delHora.Average(f => f.Personas), 1),
                delHora.Count == 0 ? 0 : delHora.Max(f => f.Personas));
        }).ToList();
    }

    // average and maximum people in the room for each hour of the day
    [HttpGet("occupancy-by-hour")]
    public async Task<IActionResult> OccupancyByHour([FromQuery] int days = 7, CancellationToken ct = default) =>
        Ok(await PorHora(days, ct));

    // the three busiest hours
    [HttpGet("peak-hours")]
    public async Task<IActionResult> PeakHours([FromQuery] int days = 7, CancellationToken ct = default) =>
        Ok((await PorHora(days, ct)).Where(h => h.Muestras > 0).OrderByDescending(h => h.Promedio).Take(3));

    // average wait (arrival to called) and average consultation length
    [HttpGet("wait-times")]
    public async Task<IActionResult> WaitTimes([FromQuery] int days = 30, CancellationToken ct = default)
    {
        var desde = DateTime.UtcNow.AddDays(-Math.Clamp(days, 1, 365));
        var turnos = await db.Turnos.AsNoTracking().Where(t => t.LlegadaEn >= desde)
            .Select(t => new { t.LlegadaEn, t.LlamadoEn, t.InicioConsulta, t.FinConsulta }).ToListAsync(ct);

        var esperas = turnos.Select(t => Estadisticas.Minutos(t.LlegadaEn, t.LlamadoEn)).OfType<double>().ToList();
        var consultas = turnos.Select(t => Estadisticas.Minutos(t.InicioConsulta, t.FinConsulta)).OfType<double>().ToList();

        return Ok(new
        {
            turnos = turnos.Count,
            esperaPromedioMin = esperas.Count == 0 ? 0 : Math.Round(esperas.Average(), 1),
            consultaPromedioMin = consultas.Count == 0 ? 0 : Math.Round(consultas.Average(), 1)
        });
    }
}
