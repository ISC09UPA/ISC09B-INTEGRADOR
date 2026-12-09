using CiudadInteligente.Domain.Entities;

namespace CiudadInteligente.Application.Interfaces;

// ============================================================================
// Puertos hacia servicios externos. Cada uno tiene una implementación LOCAL
// (para desarrollar sin Azure) y una implementación AZURE. La implementación
// se elige sola según las variables de entorno (ver Infrastructure/DependencyInjection.cs).
// ============================================================================

public class ResultadoClasificacion
{
    public string Tipo { get; set; } = string.Empty;      // Automóvil, Camioneta, Camión, Motocicleta, Autobús...
    public int Confianza { get; set; }                     // 0 - 100
    public bool EsVehiculo { get; set; } = true;
    public List<string> Etiquetas { get; set; } = new();
    public string Motor { get; set; } = string.Empty;
}

// Local: ClasificadorSimulado · Azure: ClasificadorCustomVision (modelo propio Cruce IA) o ClasificadorAzureVision (Computer Vision)
public interface IClasificadorImagen
{
    Task<ResultadoClasificacion> ClasificarAsync(Stream imagen, string contentType, CancellationToken ct = default);
}

// Local: carpeta wwwroot/uploads · Azure: Blob Storage (contenedor privado "incidentes" + enlaces SAS)
public interface IAlmacenImagenes
{
    // Guarda con un nombre único dentro de la carpeta. Regresa la referencia (ruta del blob).
    Task<string> GuardarAsync(Stream imagen, string carpeta, string extension, string contentType, CancellationToken ct = default);

    // Guarda/reemplaza en una ruta fija (ej. la última captura de la cámara)
    Task<string> ReemplazarAsync(Stream imagen, string ruta, string contentType, CancellationToken ct = default);

    // URL para que la app muestre la imagen (local: /uploads/..., Azure: enlace SAS temporal)
    string? ObtenerUrl(string? referencia);
}

// Cola entre microservicios para avisar que hay una alerta que notificar.
// Local: canal en memoria · Azure: Service Bus, cola "alertas"
public interface IPublicadorEventos
{
    Task PublicarAlertaAsync(int alertaId, CancellationToken ct = default);
}

// Entrada de telemetría por HTTP (respaldo o modo local). Nunca se procesa directo:
// se encola, igual que lo que llega por IoT Hub.
// Local: canal en memoria · Azure: Service Bus, cola "telemetria"
public interface IColaTelemetria
{
    Task EncolarAsync(string mensajeJson, CancellationToken ct = default);
}

// Envía comandos a la Raspberry.
// Local: no hace nada (la Raspberry los consulta por HTTP) · Azure: IoT Hub, mensajes nube -> dispositivo
public interface IEnviadorComandos
{
    bool EntregaDirecta { get; }
    Task<bool> EnviarAsync(Comando comando, CancellationToken ct = default);
}

// Notificaciones push.
// Local: registro en consola (+ Expo Push opcional) · Azure: Notification Hubs (centro "alertas-cruce")
public interface INotificador
{
    string Nombre { get; }
    Task RegistrarDispositivoAsync(DispositivoNotificacion dispositivo, string rol, CancellationToken ct = default);
    Task EliminarDispositivoAsync(DispositivoNotificacion dispositivo, CancellationToken ct = default);
    Task EnviarAsync(string titulo, string mensaje, IReadOnlyList<DispositivoNotificacion> destinatarios,
        IDictionary<string, string> datos, CancellationToken ct = default);
}

// Genera el token JWT (se implementa en el proyecto Web)
public interface IGeneradorToken
{
    (string Token, DateTime ExpiraEn) Generar(Usuario usuario);
}
