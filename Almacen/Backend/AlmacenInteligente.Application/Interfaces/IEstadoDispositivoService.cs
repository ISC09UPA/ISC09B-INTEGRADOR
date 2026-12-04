using AlmacenInteligente.Application.Common;
using AlmacenInteligente.Application.DTOs;

namespace AlmacenInteligente.Application.Interfaces;

public interface IEstadoDispositivoService
{
    Task<Resultado<EstadoDispositivoDto>> ObtenerAsync(string? dispositivoId, CancellationToken ct = default);
}
