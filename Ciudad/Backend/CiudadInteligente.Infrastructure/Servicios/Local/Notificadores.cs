using System.Net.Http.Json;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace CiudadInteligente.Infrastructure.Servicios.Local;

// LOCAL: solo escribe la notificación en la consola del backend.
public class NotificadorConsola : INotificador
{
    private readonly ILogger<NotificadorConsola> _log;
    public NotificadorConsola(ILogger<NotificadorConsola> log) => _log = log;

    public string Nombre => "Consola";

    public Task RegistrarDispositivoAsync(DispositivoNotificacion dispositivo, string rol, CancellationToken ct = default)
    {
        _log.LogInformation("Dispositivo registrado para notificaciones: usuario {Usuario} ({Rol}), {Tipo}/{Plataforma}",
            dispositivo.UsuarioId, rol, dispositivo.TipoToken, dispositivo.Plataforma);
        return Task.CompletedTask;
    }

    public Task EliminarDispositivoAsync(DispositivoNotificacion dispositivo, CancellationToken ct = default) => Task.CompletedTask;

    public Task EnviarAsync(string titulo, string mensaje, IReadOnlyList<DispositivoNotificacion> destinatarios,
        IDictionary<string, string> datos, CancellationToken ct = default)
    {
        _log.LogWarning("🔔 NOTIFICACIÓN a {N} administrador(es): {Titulo} — {Mensaje}", destinatarios.Count, titulo, mensaje);
        return Task.CompletedTask;
    }
}

// OPCIONAL (EXPO_PUSH_ENABLED=true): envía push con el servicio de Expo a los tokens "ExponentPushToken[...]".
// Útil para probar en una build de desarrollo de Expo sin configurar Notification Hubs.
public class NotificadorExpo : INotificador
{
    private readonly IHttpClientFactory _http;
    private readonly ILogger<NotificadorExpo> _log;

    public NotificadorExpo(IHttpClientFactory http, ILogger<NotificadorExpo> log)
    {
        _http = http;
        _log = log;
    }

    public string Nombre => "Expo Push";

    public Task RegistrarDispositivoAsync(DispositivoNotificacion dispositivo, string rol, CancellationToken ct = default) => Task.CompletedTask;
    public Task EliminarDispositivoAsync(DispositivoNotificacion dispositivo, CancellationToken ct = default) => Task.CompletedTask;

    public async Task EnviarAsync(string titulo, string mensaje, IReadOnlyList<DispositivoNotificacion> destinatarios,
        IDictionary<string, string> datos, CancellationToken ct = default)
    {
        var tokens = destinatarios.Where(d => d.TipoToken == "expo").Select(d => d.Token).Distinct().ToList();
        if (tokens.Count == 0) return;

        var cuerpo = tokens.Select(t => new
        {
            to = t,
            title = titulo,
            body = mensaje,
            data = datos,
            sound = "default",
            priority = "high",
            channelId = "alertas"
        });

        try
        {
            var cliente = _http.CreateClient("expo");
            var respuesta = await cliente.PostAsJsonAsync("https://exp.host/--/api/v2/push/send", cuerpo, ct);
            if (!respuesta.IsSuccessStatusCode)
                _log.LogWarning("Expo Push respondió {Codigo}", (int)respuesta.StatusCode);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "No se pudo enviar la notificación por Expo Push");
        }
    }
}

// Combina los notificadores configurados (consola siempre + Notification Hubs y/o Expo)
public class NotificadorCompuesto : INotificador
{
    private readonly IReadOnlyList<INotificador> _notificadores;
    private readonly ILogger<NotificadorCompuesto> _log;

    public NotificadorCompuesto(IEnumerable<INotificador> notificadores, ILogger<NotificadorCompuesto> log)
    {
        _notificadores = notificadores.ToList();
        _log = log;
    }

    public string Nombre => string.Join(" + ", _notificadores.Select(n => n.Nombre));

    public async Task RegistrarDispositivoAsync(DispositivoNotificacion dispositivo, string rol, CancellationToken ct = default)
    {
        foreach (var n in _notificadores)
        {
            try { await n.RegistrarDispositivoAsync(dispositivo, rol, ct); }
            catch (Exception ex) { _log.LogWarning(ex, "{Notificador}: no se pudo registrar el dispositivo", n.Nombre); }
        }
    }

    public async Task EliminarDispositivoAsync(DispositivoNotificacion dispositivo, CancellationToken ct = default)
    {
        foreach (var n in _notificadores)
        {
            try { await n.EliminarDispositivoAsync(dispositivo, ct); }
            catch (Exception ex) { _log.LogWarning(ex, "{Notificador}: no se pudo eliminar el dispositivo", n.Nombre); }
        }
    }

    public async Task EnviarAsync(string titulo, string mensaje, IReadOnlyList<DispositivoNotificacion> destinatarios,
        IDictionary<string, string> datos, CancellationToken ct = default)
    {
        foreach (var n in _notificadores)
        {
            try { await n.EnviarAsync(titulo, mensaje, destinatarios, datos, ct); }
            catch (Exception ex) { _log.LogWarning(ex, "{Notificador}: no se pudo enviar la notificación", n.Nombre); }
        }
    }
}
