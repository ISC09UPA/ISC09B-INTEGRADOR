using CiudadInteligente.Application.DTOs;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Application.Mappings;
using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Application.Services;

// Parte "dispositivos" del microservicio de usuarios y dispositivos:
// comandos pendientes de la Raspberry y la cámara del cruce.
public class DispositivoService : IDispositivoService
{
    private readonly ICruceRepository _cruces;
    private readonly IComandoRepository _comandos;
    private readonly IUnidadDeTrabajo _uow;
    private readonly IAlmacenImagenes _almacen;
    private readonly IReloj _reloj;
    private readonly OpcionesCiudad _opciones;

    public DispositivoService(
        ICruceRepository cruces,
        IComandoRepository comandos,
        IUnidadDeTrabajo uow,
        IAlmacenImagenes almacen,
        IReloj reloj,
        OpcionesCiudad opciones)
    {
        _cruces = cruces;
        _comandos = comandos;
        _uow = uow;
        _almacen = almacen;
        _reloj = reloj;
        _opciones = opciones;
    }

    public async Task<bool> EsDispositivoConocidoAsync(string deviceId)
    {
        var cruce = await _cruces.ObtenerAsync();
        return string.Equals(cruce.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase);
    }

    // La Raspberry (o el simulador) consulta sus comandos cuando no usa IoT Hub
    public async Task<List<ComandoDto>> ObtenerComandosPendientesAsync(string deviceId)
    {
        var pendientes = await _comandos.ObtenerPendientesAsync(deviceId);
        foreach (var c in pendientes)
        {
            c.Estado = EstadoComando.Enviado;
            c.ActualizadoEn = _reloj.AhoraUtc;
        }
        if (pendientes.Count > 0) await _uow.GuardarCambiosAsync();
        return pendientes.Select(c => c.ToDto()).ToList();
    }

    public async Task<bool> ConfirmarComandoAsync(string deviceId, int comandoId, bool exito)
    {
        var comando = await _comandos.ObtenerPorIdAsync(comandoId);
        if (comando is null || !string.Equals(comando.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase)) return false;

        comando.Estado = exito ? EstadoComando.Confirmado : EstadoComando.Fallido;
        comando.ActualizadoEn = _reloj.AhoraUtc;
        await _uow.GuardarCambiosAsync();
        return true;
    }

    // La Raspberry sube la foto más reciente de la cámara del cruce (se reemplaza la anterior)
    public async Task<string> GuardarCapturaAsync(string deviceId, Stream imagen, string contentType)
    {
        var cruce = await _cruces.ObtenerAsync();
        var extension = contentType == "image/png" ? "png" : "jpg";
        var referencia = await _almacen.ReemplazarAsync(imagen, $"camara/{deviceId}/ultima.{extension}", contentType);

        cruce.UltimaCapturaRef = referencia;
        cruce.UltimaCapturaEn = _reloj.AhoraUtc;
        await _uow.GuardarCambiosAsync();
        return referencia;
    }

    public async Task<CamaraDto> ObtenerCamaraAsync()
    {
        var cruce = await _cruces.ObtenerAsync();
        var estado = cruce.ToEstadoDto(_reloj, _opciones, 0);

        string? url = null;
        if (cruce.UltimaCapturaRef != null)
        {
            url = _almacen.ObtenerUrl(cruce.UltimaCapturaRef);
            // evita que la app muestre una versión en caché de la misma ruta
            if (url != null && cruce.UltimaCapturaEn.HasValue)
                url += (url.Contains('?') ? "&" : "?") + "v=" + cruce.UltimaCapturaEn.Value.Ticks;
        }

        return new CamaraDto
        {
            Disponible = url != null,
            Url = url,
            Hora = cruce.UltimaCapturaEn.HasValue ? _reloj.ALocal(cruce.UltimaCapturaEn.Value).ToString("HH:mm:ss") : null,
            HaceSegundos = cruce.UltimaCapturaEn.HasValue
                ? Math.Max(0, (int)(_reloj.AhoraUtc - cruce.UltimaCapturaEn.Value).TotalSeconds)
                : null,
            DispositivoEnLinea = estado.DispositivoEnLinea,
            DeviceId = cruce.DeviceId,
            Carriles = estado.Carriles
        };
    }
}
