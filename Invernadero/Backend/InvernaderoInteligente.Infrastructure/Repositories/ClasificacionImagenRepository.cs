using InvernaderoInteligente.Application.Interfaces;
using InvernaderoInteligente.Domain.Entities;
using InvernaderoInteligente.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InvernaderoInteligente.Infrastructure.Repositories;

public sealed class ClasificacionImagenRepository : IClasificacionImagenRepository
{
    private readonly AppDbContext _context;

    public ClasificacionImagenRepository(AppDbContext context) => _context = context;

    public async Task GuardarAsync(ImageClassificationResultDto result, CancellationToken ct = default)
    {
        _context.Clasificaciones.Add(new ClasificacionImagen
        {
            blobName = result.BlobName,
            topTag = result.TopTag,
            topProbability = result.TopProbability,
            fecha_Clasificacion = result.ClassifiedAtUtc
        });
        await _context.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ImageClassificationResultDto>> ObtenerUltimasAsync(
        int cantidad = 10,
        CancellationToken ct = default)
    {
        return await _context.Clasificaciones
            .OrderByDescending(c => c.fecha_Clasificacion)
            .Take(cantidad)
            .Select(c => new ImageClassificationResultDto(
                c.blobName,
                c.topTag,
                c.topProbability,
                Array.Empty<PredictionDto>(),
                c.fecha_Clasificacion))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ClasificacionDto>> ObtenerListaAsync(
        int cantidad = 20,
        CancellationToken ct = default)
    {
        return await _context.Clasificaciones
            .OrderByDescending(c => c.fecha_Clasificacion)
            .Take(cantidad)
            .Select(c => new ClasificacionDto(
                c.id_Clasificacion,
                c.blobName,
                c.topTag,
                c.topProbability,
                c.fecha_Clasificacion))
            .ToListAsync(ct);
    }
}
