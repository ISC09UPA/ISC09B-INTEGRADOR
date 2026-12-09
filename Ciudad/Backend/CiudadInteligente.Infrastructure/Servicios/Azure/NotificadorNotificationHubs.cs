using System.Text.Json;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Infrastructure.Configuracion;
using Microsoft.Azure.NotificationHubs;
using Microsoft.Extensions.Logging;

namespace CiudadInteligente.Infrastructure.Servicios.Azure;

// AZURE: notificaciones push con Notification Hubs (centro "alertas-cruce").
// Cada teléfono se registra como "instalación" con las etiquetas rol:admin / usuario:{id};
// las alertas se envían a la etiqueta rol:admin (FCM v1 para Android y APNs para iOS).
// Se activa con NOTIFHUB_FULL (directiva DefaultFullSharedAccessSignature del centro).
// Requiere configurar Firebase (FCM v1) en el centro: ver Docs/GUIA_AZURE.md.
public class NotificadorNotificationHubs : INotificador
{
    private readonly NotificationHubClient _hub;
    private readonly ILogger<NotificadorNotificationHubs> _log;

    public NotificadorNotificationHubs(ConfiguracionAzure config, ILogger<NotificadorNotificationHubs> log)
    {
        _hub = NotificationHubClient.CreateClientFromConnectionString(config.NotificationHubConnectionString!, config.NotificationHubNombre);
        _log = log;
    }

    public string Nombre => "Azure Notification Hubs";

    public async Task RegistrarDispositivoAsync(DispositivoNotificacion dispositivo, string rol, CancellationToken ct = default)
    {
        if (dispositivo.TipoToken == "expo") return;      // los tokens de Expo no sirven para Notification Hubs

        var instalacion = new Installation
        {
            InstallationId = IdInstalacion(dispositivo),
            PushChannel = dispositivo.Token,
            Platform = dispositivo.TipoToken == "apns" ? NotificationPlatform.Apns : NotificationPlatform.FcmV1,
            Tags = new List<string> { $"rol:{rol}", $"usuario:{dispositivo.UsuarioId}" }
        };
        await _hub.CreateOrUpdateInstallationAsync(instalacion, ct);
    }

    public async Task EliminarDispositivoAsync(DispositivoNotificacion dispositivo, CancellationToken ct = default)
    {
        if (dispositivo.TipoToken == "expo") return;
        await _hub.DeleteInstallationAsync(IdInstalacion(dispositivo), ct);
    }

    public async Task EnviarAsync(string titulo, string mensaje, IReadOnlyList<DispositivoNotificacion> destinatarios,
        IDictionary<string, string> datos, CancellationToken ct = default)
    {
        const string etiqueta = "rol:admin";

        var fcm = JsonSerializer.Serialize(new
        {
            message = new
            {
                notification = new { title = titulo, body = mensaje },
                data = datos,
                android = new { priority = "high", notification = new { channel_id = "alertas" } }
            }
        });
        var apns = JsonSerializer.Serialize(new
        {
            aps = new { alert = new { title = titulo, body = mensaje }, sound = "default" },
            datos
        });

        var resultado = await _hub.SendFcmV1NativeNotificationAsync(fcm, etiqueta, ct);
        _log.LogInformation("Notification Hubs (FCM v1): {Estado}", resultado.State);

        if (destinatarios.Any(d => d.TipoToken == "apns"))
            await _hub.SendAppleNativeNotificationAsync(apns, etiqueta, ct);
    }

    private static string IdInstalacion(DispositivoNotificacion d) =>
        "disp-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(d.Token)))[..32].ToLowerInvariant();
}
