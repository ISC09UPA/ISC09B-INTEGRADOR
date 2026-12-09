using CiudadInteligente.Application.DTOs;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Application.Mappings;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Application.Services;

// MICROSERVICIO DE ALERTAS: consulta y atención de alertas, registro de teléfonos
// y envío de notificaciones push (cuando llega un aviso por la cola "alertas").
public class AlertaService : IAlertaService
{
    private readonly IAlertaRepository _alertas;
    private readonly IDispositivoNotificacionRepository _dispositivos;
    private readonly IUnidadDeTrabajo _uow;
    private readonly INotificador _notificador;
    private readonly IReloj _reloj;

    public AlertaService(
        IAlertaRepository alertas,
        IDispositivoNotificacionRepository dispositivos,
        IUnidadDeTrabajo uow,
        INotificador notificador,
        IReloj reloj)
    {
        _alertas = alertas;
        _dispositivos = dispositivos;
        _uow = uow;
        _notificador = notificador;
        _reloj = reloj;
    }

    public async Task<List<AlertaDto>> ObtenerAsync(bool soloPendientes, int limite = 30)
    {
        var alertas = await _alertas.ObtenerAsync(Math.Clamp(limite, 1, 200), soloPendientes);
        return alertas.Select(a => a.ToDto(_reloj)).ToList();
    }

    public async Task<ResumenAlertasDto> ObtenerResumenAsync()
    {
        var pendientes = await _alertas.ContarPendientesAsync();
        var ultima = await _alertas.ObtenerUltimaAsync();
        return new ResumenAlertasDto
        {
            Pendientes = pendientes,
            UltimaId = ultima?.Id,
            Ultima = ultima?.ToDto(_reloj)
        };
    }

    public async Task<bool> AtenderAsync(int id)
    {
        var alerta = await _alertas.ObtenerPorIdAsync(id);
        if (alerta is null) return false;
        alerta.Atendida = true;
        await _uow.GuardarCambiosAsync();
        return true;
    }

    public Task<int> AtenderTodasAsync() => _alertas.MarcarTodasAtendidasAsync();

    // Lo invoca el consumidor de la cola "alertas"
    public async Task NotificarAsync(int alertaId, CancellationToken ct = default)
    {
        var alerta = await _alertas.ObtenerPorIdAsync(alertaId);
        if (alerta is null || alerta.Notificada) return;    // idempotente: la cola puede entregar dos veces

        var administradores = await _dispositivos.ObtenerDeRolAsync(RolUsuario.Admin);
        await _notificador.EnviarAsync(alerta.Titulo, alerta.Detalle, administradores,
            new Dictionary<string, string>
            {
                ["alertaId"] = alerta.Id.ToString(),
                ["tipo"] = alerta.Tipo.ToString(),
                ["pantalla"] = "Alertas"
            }, ct);

        alerta.Notificada = true;
        await _uow.GuardarCambiosAsync(ct);
    }

    public async Task RegistrarDispositivoAsync(int usuarioId, string rol, RegistroNotificacionDto dto)
    {
        var token = (dto.Token ?? string.Empty).Trim();
        if (token.Length is < 10 or > 500) throw new ArgumentException("Token de notificaciones inválido");

        var tipo = (dto.TipoToken ?? "fcm").Trim().ToLowerInvariant();
        if (tipo is not ("fcm" or "apns" or "expo")) throw new ArgumentException("tipoToken debe ser fcm, apns o expo");

        var plataforma = (dto.Plataforma ?? "android").Trim().ToLowerInvariant();
        if (plataforma is not ("android" or "ios" or "web")) plataforma = "android";

        var existente = await _dispositivos.ObtenerPorTokenAsync(token);
        if (existente is null)
        {
            existente = new DispositivoNotificacion { Token = token };
            _dispositivos.Agregar(existente);
        }
        existente.UsuarioId = usuarioId;
        existente.TipoToken = tipo;
        existente.Plataforma = plataforma;
        existente.ActualizadoEn = _reloj.AhoraUtc;
        await _uow.GuardarCambiosAsync();

        await _notificador.RegistrarDispositivoAsync(existente, rol);
    }

    public async Task EliminarDispositivoAsync(int usuarioId, string token)
    {
        var existente = await _dispositivos.ObtenerPorTokenAsync(token);
        if (existente is null || existente.UsuarioId != usuarioId) return;

        await _notificador.EliminarDispositivoAsync(existente);
        _dispositivos.Eliminar(existente);
        await _uow.GuardarCambiosAsync();
    }
}
