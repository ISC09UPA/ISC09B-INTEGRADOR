using InvernaderoInteligente.Application.Interfaces;
using InvernaderoInteligente.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using PrediccionRiegoEntity = InvernaderoInteligente.Domain.Entities.PrediccionRiegoRegistro;

namespace InvernaderoInteligente.Infrastructure.Repositories;

public sealed class PrediccionRiegoRepository : IPrediccionRiegoRepository
{
    private readonly AppDbContext _context;

    public PrediccionRiegoRepository(AppDbContext context) => _context = context;

    public async Task GuardarAsync(
        string dispositivo,
        IReadOnlyList<PrediccionRiego> predicciones,
        CancellationToken ct = default)
    {
        var ahora = DateTime.UtcNow;
        foreach (var p in predicciones)
        {
            _context.Predicciones.Add(new PrediccionRiegoEntity
            {
                dispositivo = dispositivo,
                maceta = p.Maceta,
                regar = p.Regar,
                fecha_Prediccion = ahora
            });
        }
        await _context.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PrediccionRegistroDto>> ObtenerUltimasAsync(
        int cantidad = 20,
        CancellationToken ct = default)
    {
        return await _context.Predicciones
            .OrderByDescending(p => p.fecha_Prediccion)
            .Take(cantidad)
            .Select(p => new PrediccionRegistroDto(
                p.id_Prediccion,
                p.dispositivo,
                p.maceta,
                p.regar,
                p.fecha_Prediccion))
            .ToListAsync(ct);
    }
}
