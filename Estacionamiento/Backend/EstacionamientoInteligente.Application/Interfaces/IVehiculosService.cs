using EstacionamientoInteligente.Domain.DTOs;

namespace EstacionamientoInteligente.Application.Interfaces;

/// <summary>
/// Gestión de vehículos, pantalla 6 (CU-12 a CU-16).
/// Si el id no existe lanzan <c>ExcepcionNoEncontrado</c> (404); si la placa no es válida, <c>ExcepcionDominio</c> (400);
/// si la placa ya está registrada o el vehículo ya tenía ese estado, <c>ExcepcionConflicto</c> (409).
/// </summary>
public interface IVehiculosService
{
    /// <param name="textoPlaca">Parte de la placa escrita en el buscador; null para no filtrar.</param>
    Task<IReadOnlyList<VehiculoDto>> ListarAsync(string? textoPlaca, FiltroVehiculos filtro);

    /// <summary>Valida la placa, que no esté repetida y, si viene, que exista el correo del dueño.</summary>
    Task<VehiculoDto> DarDeAltaAsync(AltaVehiculoRequest request);

    Task<VehiculoDto> DarDeBajaAsync(Guid id);

    Task<VehiculoDto> ReactivarAsync(Guid id);

    /// <summary>Corrige una "placa no legible" y atiende su alerta pendiente.</summary>
    /// <param name="administradorId">El id que viene en el token; queda como quien atendió la alerta.</param>
    Task<VehiculoDto> CorregirPlacaAsync(Guid id, CorregirPlacaRequest request, Guid administradorId);

    /// <summary>
    /// Cambia placa (opcional), tipo y dueño. Si se le pone placa a uno "no legible", su alerta queda atendida.
    /// Lanza <c>ExcepcionNoEncontrado</c> si no existe el vehículo o el correo.
    /// </summary>
    /// <param name="administradorId">El id que viene en el token; queda como quien atendió la alerta.</param>
    Task<VehiculoDto> EditarAsync(Guid id, EditarVehiculoRequest request, Guid administradorId);
}
