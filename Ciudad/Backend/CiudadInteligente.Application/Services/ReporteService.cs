using CiudadInteligente.Application.DTOs;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Application.Mappings;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Application.Services;

// Reportes ciudadanos (tabla Incidentes): foto + clasificación del vehículo con IA.
public class ReporteService : IReporteService
{
    public const string CarpetaFotos = "incidentes";

    private readonly IReporteRepository _reportes;
    private readonly ICruceRepository _cruces;
    private readonly IUnidadDeTrabajo _uow;
    private readonly GeneradorAlertas _alertas;
    private readonly IClasificadorImagen _clasificador;
    private readonly IAlmacenImagenes _almacen;
    private readonly IReloj _reloj;

    public ReporteService(
        IReporteRepository reportes,
        ICruceRepository cruces,
        IUnidadDeTrabajo uow,
        GeneradorAlertas alertas,
        IClasificadorImagen clasificador,
        IAlmacenImagenes almacen,
        IReloj reloj)
    {
        _reportes = reportes;
        _cruces = cruces;
        _uow = uow;
        _alertas = alertas;
        _clasificador = clasificador;
        _almacen = almacen;
        _reloj = reloj;
    }

    public async Task<List<ReporteDto>> ObtenerTodosAsync(EstadoIncidente? estado)
    {
        var ubicacion = (await _cruces.ObtenerAsync()).Nombre;
        var reportes = await _reportes.ObtenerTodosAsync(estado);
        return reportes.Select(r => r.ToDto(_reloj, _almacen.ObtenerUrl(r.FotoRef), ubicacion)).ToList();
    }

    public async Task<List<ReporteDto>> ObtenerMiosAsync(int usuarioId)
    {
        var ubicacion = (await _cruces.ObtenerAsync()).Nombre;
        var reportes = await _reportes.ObtenerDeUsuarioAsync(usuarioId);
        return reportes.Select(r => r.ToDto(_reloj, _almacen.ObtenerUrl(r.FotoRef), ubicacion)).ToList();
    }

    public async Task<ReporteDto?> ObtenerAsync(int id, int usuarioId, bool esAdmin)
    {
        var reporte = await _reportes.ObtenerPorIdAsync(id);
        if (reporte is null) return null;
        if (!esAdmin && reporte.UsuarioId != usuarioId) return null;   // un ciudadano solo ve los suyos
        var ubicacion = (await _cruces.ObtenerAsync()).Nombre;
        return reporte.ToDto(_reloj, _almacen.ObtenerUrl(reporte.FotoRef), ubicacion);
    }

    public async Task<ReporteDto> CrearAsync(CrearReporteDto dto, int usuarioId)
    {
        if (!Enum.IsDefined(dto.TipoIncidente))
            throw new ArgumentException("Tipo de incidente no válido");

        // La foto debe haber pasado por /Reportes/clasificar (se guardó en nuestra carpeta/contenedor)
        var fotoRef = (dto.FotoUrl ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(fotoRef) || !fotoRef.StartsWith(CarpetaFotos + "/") || fotoRef.Contains(".."))
            throw new ArgumentException("Primero toma la foto para clasificarla");

        var comentario = dto.Comentario?.Trim();
        if (comentario?.Length > 500) comentario = comentario[..500];

        var reporte = new Reporte
        {
            UsuarioId = usuarioId,
            TipoIncidente = dto.TipoIncidente,
            Clasificacion = string.IsNullOrWhiteSpace(dto.Clasificacion) ? null : dto.Clasificacion.Trim()[..Math.Min(30, dto.Clasificacion.Trim().Length)],
            Confianza = Math.Clamp(dto.Confianza, 0, 100),
            Comentario = string.IsNullOrEmpty(comentario) ? null : comentario,
            FotoRef = fotoRef,
            Estado = EstadoIncidente.Abierto,
            Fecha = _reloj.AhoraUtc
        };

        _reportes.Agregar(reporte);
        await _uow.GuardarCambiosAsync();

        await _alertas.CrearAsync(TipoAlerta.Incidente,
            reporte.TipoIncidente == TipoIncidente.Accidente ? SeveridadAlerta.Alta : SeveridadAlerta.Media,
            "Incidente reportado",
            $"{Mapeos.NombreIncidente(reporte.TipoIncidente)} · {reporte.Clasificacion ?? "vehículo"} · folio {reporte.Folio}");

        var ubicacion = (await _cruces.ObtenerAsync()).Nombre;
        var creado = await _reportes.ObtenerPorIdAsync(reporte.Id) ?? reporte;
        return creado.ToDto(_reloj, _almacen.ObtenerUrl(creado.FotoRef), ubicacion);
    }

    public async Task<bool> CambiarEstadoAsync(int id, EstadoIncidente estado)
    {
        if (!Enum.IsDefined(estado)) return false;
        var reporte = await _reportes.ObtenerPorIdAsync(id);
        if (reporte is null) return false;

        reporte.Estado = estado;
        reporte.AtendidoEn = estado is EstadoIncidente.Atendido or EstadoIncidente.Descartado ? _reloj.AhoraUtc : null;
        await _uow.GuardarCambiosAsync();
        return true;
    }

    // Guarda la foto y la clasifica (tipo de vehículo)
    public async Task<ClasificacionDto> ClasificarFotoAsync(Stream imagen, string contentType)
    {
        using var buffer = new MemoryStream();
        await imagen.CopyToAsync(buffer);

        var extension = contentType switch
        {
            "image/png" => ".png",
            "image/webp" => ".webp",
            _ => ".jpg"
        };

        buffer.Position = 0;
        var referencia = await _almacen.GuardarAsync(buffer, CarpetaFotos, extension, contentType);

        buffer.Position = 0;
        var resultado = await _clasificador.ClasificarAsync(buffer, contentType);

        return new ClasificacionDto
        {
            Tipo = resultado.Tipo,
            Confianza = resultado.Confianza,
            EsVehiculo = resultado.EsVehiculo,
            Etiquetas = resultado.Etiquetas,
            FotoUrl = referencia,
            FotoVistaUrl = _almacen.ObtenerUrl(referencia),
            Motor = resultado.Motor
        };
    }
}
