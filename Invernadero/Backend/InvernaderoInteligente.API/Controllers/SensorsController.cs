using InvernaderoInteligente.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Route("api/sensors")]
public sealed class SensorsController : ControllerBase
{
    private readonly AppDbContext _context;

    public SensorsController(AppDbContext context) => _context = context;

    [HttpGet("readings")]
    public async Task<IActionResult> Readings(CancellationToken ct)
    {
        var suelo = await UltimaLecturaAsync(3, ct);
        var temperatura = await UltimaLecturaAsync(1, ct);
        var ambiente = await UltimaLecturaAsync(2, ct);
        var luminosidad = await UltimaLecturaAsync(4, ct);

        var dto = new LecturasActualesDto(
            new SensorValorDto(suelo, "%"),
            new SensorValorDto(temperatura, "°C"),
            new SensorValorDto(ambiente, "%"),
            new SensorValorDto(luminosidad, "lux"),
            DateTime.Now);

        return Ok(dto);
    }

    [HttpGet("history")]
    public async Task<IActionResult> History([FromQuery] string periodo = "7d", CancellationToken ct = default)
    {
        var dias = periodo switch
        {
            "24h" => 1,
            "30d" => 30,
            _ => 7
        };

        var desde = DateTime.Now.AddDays(-dias);
        var lecturas = await _context.Lecturas
            .Include(l => l.Sensor)
            .Where(l => l.fecha_L_Hora >= desde)
            .OrderBy(l => l.fecha_L_Hora)
            .ToListAsync(ct);

        var suelo = lecturas.Where(l => l.Sensor.id_T_Sensor == 3).Select(l => l.valor).ToArray();
        var temperatura = lecturas.Where(l => l.Sensor.id_T_Sensor == 1).Select(l => l.valor).ToArray();
        var luminosidad = lecturas.Where(l => l.Sensor.id_T_Sensor == 4).Select(l => l.valor).ToArray();
        var ambiente = lecturas.Where(l => l.Sensor.id_T_Sensor == 2).Select(l => l.valor).ToArray();

        return Ok(new
        {
            etiquetas = new[] { "Lun", "Mié", "Vie", "Hoy" },
            suelo,
            temperatura,
            luminosidad,
            ambiente
        });
    }

    private async Task<double> UltimaLecturaAsync(int idTipoSensor, CancellationToken ct)
    {
        return await _context.Lecturas
            .Include(l => l.Sensor)
            .Where(l => l.Sensor.id_T_Sensor == idTipoSensor)
            .OrderByDescending(l => l.fecha_L_Hora)
            .Select(l => l.valor)
            .FirstOrDefaultAsync(ct);
    }
}
