using Microsoft.Extensions.Configuration;

namespace CiudadInteligente.Infrastructure.Configuracion;

// Lee las claves y cadenas de conexión. Los nombres son las variables sugeridas en
// "Documentación Azure - Cruce Inteligente" (SQL_CONNECTION_STRING, BLOB_CONNECTION_STRING, ...).
// En App Service / Function App se configuran en "Variables de entorno" (Configuración de la aplicación).
// Si una variable está vacía, se usa la implementación local equivalente.
public class ConfiguracionAzure
{
    public string? SqlConnectionString { get; init; }
    public string SqliteConnectionString { get; init; } = "Data Source=ciudad.db";

    public string? BlobConnectionString { get; init; }
    public string BlobContenedor { get; init; } = "incidentes";
    public int SasMinutos { get; init; } = 60;

    public string? ServiceBusConnectionString { get; init; }
    public string ColaTelemetria { get; init; } = "telemetria";
    public string ColaAlertas { get; init; } = "alertas";

    public string? VisionKey { get; init; }
    public string? VisionEndpoint { get; init; }
    public string VisionApi { get; init; } = "4.0";       // 4.0 (Image Analysis) o 3.2

    // Modelo propio entrenado en Custom Vision (proyecto "Cruce IA": Carro, moto, chocado)
    public string? CustomVisionEndpoint { get; init; }
    public string? CustomVisionKey { get; init; }          // clave del recurso de PREDICCIÓN
    public string? CustomVisionProjectId { get; init; }
    public string CustomVisionIteracion { get; init; } = "cruce-v1";   // nombre de publicación
    public double CustomVisionUmbral { get; init; } = 0.45;            // probabilidad mínima (0-1)

    public string? IoTHubServiceConnectionString { get; init; }

    public string? NotificationHubConnectionString { get; init; }
    public string NotificationHubNombre { get; init; } = "alertas-cruce";

    public bool ExpoPushHabilitado { get; init; }

    public bool UsaSqlServer => !string.IsNullOrWhiteSpace(SqlConnectionString);
    public bool UsaBlob => !string.IsNullOrWhiteSpace(BlobConnectionString);
    public bool UsaServiceBus => !string.IsNullOrWhiteSpace(ServiceBusConnectionString);
    public bool UsaVision => !string.IsNullOrWhiteSpace(VisionKey) && !string.IsNullOrWhiteSpace(VisionEndpoint);
    public bool UsaCustomVision => !string.IsNullOrWhiteSpace(CustomVisionEndpoint) && !string.IsNullOrWhiteSpace(CustomVisionKey)
                                   && !string.IsNullOrWhiteSpace(CustomVisionProjectId);
    public bool UsaIoTHub => !string.IsNullOrWhiteSpace(IoTHubServiceConnectionString);
    public bool UsaNotificationHubs => !string.IsNullOrWhiteSpace(NotificationHubConnectionString);

    public static ConfiguracionAzure Desde(IConfiguration c) => new()
    {
        SqlConnectionString = Leer(c, "SQL_CONNECTION_STRING", "ConnectionStrings:SqlServer"),
        SqliteConnectionString = Leer(c, "ConnectionStrings:Sqlite") ?? "Data Source=ciudad.db",

        BlobConnectionString = Leer(c, "BLOB_CONNECTION_STRING", "Azure:Blob:ConnectionString"),
        BlobContenedor = Leer(c, "BLOB_CONTAINER", "Azure:Blob:Contenedor") ?? "incidentes",
        SasMinutos = int.TryParse(Leer(c, "BLOB_SAS_MINUTOS"), out var sas) ? sas : 60,

        ServiceBusConnectionString = Leer(c, "SERVICEBUS_CONNECTION_STRING", "Azure:ServiceBus:ConnectionString"),
        ColaTelemetria = Leer(c, "SERVICEBUS_QUEUE_TELEMETRIA") ?? "telemetria",
        ColaAlertas = Leer(c, "SERVICEBUS_QUEUE_ALERTAS") ?? "alertas",

        VisionKey = Leer(c, "VISION_KEY", "Azure:Vision:Key"),
        VisionEndpoint = Leer(c, "VISION_ENDPOINT", "Azure:Vision:Endpoint"),
        VisionApi = Leer(c, "VISION_API") ?? "4.0",

        CustomVisionEndpoint = Leer(c, "CUSTOMVISION_ENDPOINT", "Azure:CustomVision:Endpoint"),
        CustomVisionKey = Leer(c, "CUSTOMVISION_KEY", "Azure:CustomVision:Key"),
        CustomVisionProjectId = Leer(c, "CUSTOMVISION_PROJECT_ID", "Azure:CustomVision:ProjectId"),
        CustomVisionIteracion = Leer(c, "CUSTOMVISION_ITERATION", "Azure:CustomVision:Iteracion") ?? "cruce-v1",
        CustomVisionUmbral = double.TryParse(Leer(c, "CUSTOMVISION_UMBRAL"), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var umbral) && umbral is > 0 and < 1 ? umbral : 0.45,

        IoTHubServiceConnectionString = Leer(c, "IOTHUB_SERVICE_CONNECTION_STRING", "Azure:IoTHub:ServiceConnectionString"),

        NotificationHubConnectionString = Leer(c, "NOTIFHUB_FULL", "Azure:NotificationHubs:ConnectionString"),
        NotificationHubNombre = Leer(c, "NOTIFHUB_NAME") ?? "alertas-cruce",

        ExpoPushHabilitado = bool.TryParse(Leer(c, "EXPO_PUSH_ENABLED", "Notificaciones:ExpoPush"), out var expo) && expo
    };

    // Primera clave con valor (las variables de entorno ganan sobre appsettings.json)
    public static string? Leer(IConfiguration c, params string[] claves)
    {
        foreach (var clave in claves)
        {
            var valor = c[clave];
            if (!string.IsNullOrWhiteSpace(valor)) return valor.Trim();
        }
        return null;
    }

    // Resumen sin secretos para /salud y los logs de arranque
    public object Resumen() => new
    {
        baseDatos = UsaSqlServer ? "Azure SQL" : "SQLite local",
        fotos = UsaBlob ? $"Blob Storage ({BlobContenedor})" : "carpeta local wwwroot/uploads",
        colas = UsaServiceBus ? $"Service Bus ({ColaTelemetria}, {ColaAlertas})" : "en memoria",
        vision = UsaCustomVision
            ? $"Azure Custom Vision ({CustomVisionIteracion})" + (UsaVision ? $" + Computer Vision {VisionApi} de respaldo" : "")
            : UsaVision ? $"Azure Computer Vision {VisionApi}" : "clasificador simulado",
        comandos = UsaIoTHub ? "IoT Hub (nube -> dispositivo)" : "consulta HTTP de la Raspberry",
        notificaciones = UsaNotificationHubs ? $"Notification Hubs ({NotificationHubNombre})"
            : ExpoPushHabilitado ? "Expo Push" : "solo registro en consola"
    };
}
