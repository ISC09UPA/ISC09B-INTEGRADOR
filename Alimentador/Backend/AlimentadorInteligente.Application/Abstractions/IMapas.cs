using AlimentadorInteligente.Application.DTOs;

namespace AlimentadorInteligente.Application.Abstractions;

/// <summary>
/// Búsqueda de tiendas de abarrotes cerca de un punto (Azure Maps). Está detrás de una interfaz porque
/// la búsqueda de POIs por categoría solo existe en la API Search v1 y habrá que reemplazarla.
/// </summary>
public interface IBuscadorTiendas
{
    /// <summary>Tiendas a la redonda, ordenadas por distancia y como máximo 60.</summary>
    Task<IReadOnlyList<TiendaDto>> BuscarAsync(double lat, double lon, int radioMetros, CancellationToken ct = default);
}

/// <summary>Credencial que el móvil usa para autenticar el Azure Maps Web SDK v3.</summary>
public interface ICredencialMapa
{
    Task<CredencialMapaDto> ObtenerAsync(CancellationToken ct = default);
}
