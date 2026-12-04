using AlmacenInteligente.Application.Common;
using AlmacenInteligente.Application.DTOs;
using AlmacenInteligente.Application.Interfaces;

namespace AlmacenInteligente.Application.Services;

// Proveedores y ruta del proveedor al almacén (botón "Ver ruta" de la app, solo admin).
// Cada llamada a la ruta usa Azure Maps (Route Directions + Static Image): no va en la consulta periódica.
public class ProveedorService(
    IProveedorRepository proveedores,
    IServicioMapas mapas,
    UbicacionAlmacen almacen) : IProveedorService
{
    public async Task<Resultado<List<ProveedorDto>>> ListarAsync(CancellationToken ct = default)
    {
        var lista = await proveedores.ListarAsync(ct);
        return Resultado<List<ProveedorDto>>.Exito(lista.Select(ProveedorMapeo.Desde).ToList());
    }

    public async Task<Resultado<RutaDto>> CalcularRutaAsync(int proveedorId, CancellationToken ct = default)
    {
        var proveedor = await proveedores.ObtenerPorIdAsync(proveedorId, ct);
        if (proveedor is null)
            return Resultado<RutaDto>.Falla(TipoError.NoEncontrado, $"No existe el proveedor {proveedorId}.");

        if (proveedor.Lat is not decimal latProv || proveedor.Lon is not decimal lonProv)
            return Resultado<RutaDto>.Falla(TipoError.Conflicto, $"El proveedor {proveedor.Nombre} no tiene coordenadas registradas.");

        if (!mapas.Configurado || almacen.Lat is not double latAlm || almacen.Lon is not double lonAlm)
            return Resultado<RutaDto>.Falla(TipoError.ServicioNoDisponible, "No se pudo calcular la ruta con Azure Maps. Intenta más tarde.");

        var origen = new PuntoMapa((double)latProv, (double)lonProv);
        var destino = new PuntoMapa(latAlm, lonAlm);

        var ruta = await mapas.CalcularRutaAsync(origen, destino, ct);
        if (ruta is null)
            return Resultado<RutaDto>.Falla(TipoError.ServicioNoDisponible, "No se pudo calcular la ruta con Azure Maps. Intenta más tarde.");

        // Si la imagen falla, la ruta se entrega igual con mapaPngBase64 = null.
        var imagen = await mapas.ObtenerMapaAsync(origen, destino, ruta.Trazo, ct);

        return Resultado<RutaDto>.Exito(new RutaDto(
            proveedor.Id,
            new ProveedorPuntoDto(proveedor.Nombre, origen.Lat, origen.Lon),
            new CoordenadaDto(destino.Lat, destino.Lon),
            Math.Round(ruta.DistanciaMetros / 1000.0, 1),
            (int)Math.Ceiling(ruta.DuracionSegundos / 60.0),
            imagen is null ? null : Convert.ToBase64String(imagen),
            DateTime.UtcNow));
    }
}
