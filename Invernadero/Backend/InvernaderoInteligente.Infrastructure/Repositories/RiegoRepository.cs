using InvernaderoInteligente.Application.Interfaces;
using InvernaderoInteligente.Domain.Entities;
using InvernaderoInteligente.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InvernaderoInteligente.Infrastructure.Repositories;

public sealed class RiegoRepository : IRiegoRepository
{
    private readonly AppDbContext _context;

    public RiegoRepository(AppDbContext context) => _context = context;

    public async Task<ConfiguracionRiego> ObtenerConfiguracionAsync(CancellationToken ct = default)
    {
        var config = await _context.ConfiguracionRiego.FirstOrDefaultAsync(c => c.id_Configuracion == 1, ct);
        if (config is not null)
            return config;

        config = new ConfiguracionRiego
        {
            id_Configuracion = 1,
            automatico = true,
            umbral = 45,
            umbralMin = 25,
            umbralMax = 75,
            bombaEstado = "ready",
            segundosRestantes = 0
        };
        _context.ConfiguracionRiego.Add(config);
        await _context.SaveChangesAsync(ct);
        return config;
    }

    public Task GuardarConfiguracionAsync(ConfiguracionRiego config, CancellationToken ct = default)
    {
        _context.ConfiguracionRiego.Update(config);
        return _context.SaveChangesAsync(ct);
    }

    public async Task GuardarEventoAsync(EventoRiego evento, CancellationToken ct = default)
    {
        _context.EventosRiego.Add(evento);
        await _context.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<EventoRiego>> ObtenerEventosAsync(int mes, CancellationToken ct = default)
    {
        return await _context.EventosRiego
            .Where(e => e.fecha.Month == mes)
            .OrderByDescending(e => e.fecha)
            .ToListAsync(ct);
    }
}
