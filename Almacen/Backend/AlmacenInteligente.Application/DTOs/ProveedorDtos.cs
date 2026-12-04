using AlmacenInteligente.Domain.Entities;

namespace AlmacenInteligente.Application.DTOs;

// GET /api/proveedores
public record ProveedorDto(int Id, string Nombre, string Email, string? Telefono, string? Direccion, double? Lat, double? Lon);

public record ProveedorPuntoDto(string Nombre, double Lat, double Lon);

public record CoordenadaDto(double Lat, double Lon);

// GET /api/proveedores/{id}/ruta — ruta en auto del proveedor al almacén (Azure Maps).
// mapaPngBase64 es null si la imagen falló pero la ruta no.
public record RutaDto(
    int ProveedorId,
    ProveedorPuntoDto Proveedor,
    CoordenadaDto Almacen,
    double DistanciaKm,
    int MinutosEstimados,
    string? MapaPngBase64,
    DateTime CalculadaUtc);

public static class ProveedorMapeo
{
    public static ProveedorDto Desde(Proveedor p) => new(
        p.Id, p.Nombre, p.Email, p.Telefono, p.Direccion,
        p.Lat is decimal lat ? (double)lat : null,
        p.Lon is decimal lon ? (double)lon : null);
}

// Coordenadas del almacén (configuración Almacen:Lat y Almacen:Lon). Null si no están configuradas.
public record UbicacionAlmacen(double? Lat, double? Lon);
