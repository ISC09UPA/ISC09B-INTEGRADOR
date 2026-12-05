using InvernaderoInteligente.Domain.Entities;
using InvernaderoInteligente.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Route("api/plants")]
public sealed class PlantsController : ControllerBase
{
    private readonly AppDbContext _context;

    public PlantsController(AppDbContext context) => _context = context;

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var macetas = await _context.Macetas
            .Include(m => m.Planta)
            .Include(m => m.Cultivo)
            .OrderBy(m => m.id_Maceta)
            .ToListAsync(ct);

        var plantas = macetas.Select((m, i) => new PlantaDto(
            $"p{m.id_Maceta}",
            m.etiqueta,
            m.Planta?.nombre ?? m.etiqueta,
            m.Cultivo?.nombre ?? "Invernadero principal",
            true,
            "d1",
            "#7CB24F")).ToList();

        return Ok(new { plantas, plantaActivaId = plantas.FirstOrDefault()?.Id });
    }

    [Authorize(Roles = "Administrador")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] NuevaPlantaDto request, CancellationToken ct)
    {
        var especie = await _context.Especies.FirstOrDefaultAsync(e => e.nombre == request.Especie, ct)
            ?? await CrearEspecieAsync(request.Especie, ct);

        // El cultivo no puede hardcodearse (id_Cultivo es IDENTITY y puede no
        // existir la fila 1): se busca el cultivo por defecto o se crea.
        var cultivo = await _context.Cultivos.FirstOrDefaultAsync(c => c.nombre == CULTIVO_DEFECTO, ct)
            ?? await CrearCultivoAsync(CULTIVO_DEFECTO, ct);

        var maceta = new Maceta
        {
            id_Cultivo = cultivo.id_Cultivo,
            id_Planta = especie.id_Planta,
            etiqueta = request.Nombre,
            Fecha_Siembra = DateTime.Now
        };
        _context.Macetas.Add(maceta);
        await _context.SaveChangesAsync(ct);

        return Ok(new PlantaDto(
            $"p{maceta.id_Maceta}",
            request.Nombre,
            request.Especie,
            CULTIVO_DEFECTO,
            true,
            request.DispositivoId,
            "#5E9B47"));
    }

    [HttpPatch("active")]
    public async Task<IActionResult> Active([FromBody] PlantaActivaDto request, CancellationToken ct)
    {
        // La planta activa es preferencia de la sesión; se devuelve sin persistir por ahora.
        await Task.CompletedTask;
        return Ok(new { plantaActivaId = request.Id });
    }

    [HttpGet("device")]
    public IActionResult Device() =>
        Ok(new DispositivoDto("d1", "Raspberry Pi 4", "GH-001", "v1.8.2", "Actualizado", true, true));

    private async Task<Especie> CrearEspecieAsync(string nombre, CancellationToken ct)
    {
        var especie = new Especie { nombre = nombre };
        _context.Especies.Add(especie);
        await _context.SaveChangesAsync(ct);
        return especie;
    }

    private const string CULTIVO_DEFECTO = "Invernadero principal";

    private async Task<Cultivo> CrearCultivoAsync(string nombre, CancellationToken ct)
    {
        var cultivo = new Cultivo
        {
            nombre = nombre,
            humedad_Min = 30,
            humedad_Max = 70,
        };
        _context.Cultivos.Add(cultivo);
        await _context.SaveChangesAsync(ct);
        return cultivo;
    }
}

public sealed record NuevaPlantaDto(string Nombre, string Especie, string? DispositivoId);
public sealed record PlantaActivaDto(string Id);
