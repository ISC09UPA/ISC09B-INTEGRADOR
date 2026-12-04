using AlmacenInteligente.Application.Common;
using AlmacenInteligente.Application.DTOs;

namespace AlmacenInteligente.Application.Interfaces;

public interface IProveedorService
{
    Task<Resultado<List<ProveedorDto>>> ListarAsync(CancellationToken ct = default);
    Task<Resultado<RutaDto>> CalcularRutaAsync(int proveedorId, CancellationToken ct = default);
}
