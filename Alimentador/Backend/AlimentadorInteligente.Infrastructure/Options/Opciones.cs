using AlimentadorInteligente.Application;

namespace AlimentadorInteligente.Infrastructure.Options;

public class JwtOptions
{
    public const string Seccion = "Jwt";
    public string Issuer { get; set; } = "AlimentadorInteligente";
    public string Audience { get; set; } = "AlimentadorInteligente.App";
    /// <summary>Clave de firma; se configura con user-secrets o variables de entorno, nunca en Git.</summary>
    public string Key { get; set; } = string.Empty;
    public int AccessTokenMinutos { get; set; } = 15;
}

public class BlobStorageOptions
{
    public const string Seccion = "BlobStorage";
    /// <summary>Cadena con AccountKey (Azurite o pruebas). Si está, tiene prioridad sobre <see cref="ServiceUri"/>.</summary>
    public string ConnectionString { get; set; } = string.Empty;
    /// <summary>
    /// Endpoint de la cuenta (https://&lt;cuenta&gt;.blob.core.windows.net). Se autentica con DefaultAzureCredential:
    /// identidad administrada en App Service, la sesión de `az login` en tu PC. Sin llaves en la configuración.
    /// </summary>
    public string ServiceUri { get; set; } = string.Empty;
}

public class ExpoPushOptions
{
    public const string Seccion = "ExpoPush";
    public string Url { get; set; } = "https://exp.host/--/api/v2/push/send";
    public string? AccessToken { get; set; }
}

/// <summary>
/// Correo de alertas con Azure Communication Services (sección "Email"). Hereda de
/// <see cref="NotificacionEmailOpciones"/> para que AlertaService conozca los tipos importantes sin
/// depender de Infrastructure; se configura una sola vez y se comparte la misma instancia.
/// </summary>
public class EmailOptions : NotificacionEmailOpciones
{
    /// <summary>Cadena de conexión del recurso (desarrollo o pruebas). Si está, tiene prioridad sobre <see cref="Endpoint"/>.</summary>
    public string ConnectionString { get; set; } = string.Empty;
    /// <summary>
    /// Endpoint del recurso (https://&lt;recurso&gt;.communication.azure.com). Se autentica con
    /// DefaultAzureCredential: identidad administrada en App Service, la sesión de `az login` en tu PC.
    /// </summary>
    public string Endpoint { get; set; } = string.Empty;
    /// <summary>Remitente verificado del dominio de correo, p.ej. DoNotReply@xxxxxxxx.azurecomm.net.</summary>
    public string Remitente { get; set; } = string.Empty;
}

public class AzureMapsOptions
{
    public const string Seccion = "AzureMaps";
    /// <summary>Llave de suscripción de desarrollo; si está, tiene prioridad sobre <see cref="ClientId"/>.</summary>
    public string SubscriptionKey { get; set; } = string.Empty;
    /// <summary>Client ID de la cuenta de Azure Maps para el header x-ms-client-id con token de Entra ID.</summary>
    public string ClientId { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://atlas.microsoft.com";
}

/// <summary>
/// Cola de alertas pendientes de notificar (sección "ServiceBus"). Sin cadena de conexión ni namespace
/// configurado la API despacha en el mismo proceso, para que desarrollo y pruebas sigan funcionando.
/// </summary>
public class ServiceBusOptions
{
    public const string Seccion = "ServiceBus";
    /// <summary>Cadena de conexión con llave (desarrollo o pruebas). Si está, tiene prioridad sobre <see cref="FullyQualifiedNamespace"/>.</summary>
    public string ConnectionString { get; set; } = string.Empty;
    /// <summary>
    /// Namespace del recurso (&lt;recurso&gt;.servicebus.windows.net). Se autentica con DefaultAzureCredential:
    /// identidad administrada en App Service, la sesión de `az login` en tu PC. Sin llaves en la configuración.
    /// </summary>
    public string FullyQualifiedNamespace { get; set; } = string.Empty;
    public string Cola { get; set; } = "alertas";
}

/// <summary>
/// Azure OpenAI con un modelo de visión (sección "AzureOpenAI"), para identificar mascotas por foto.
/// </summary>
public class AzureOpenAIOptions
{
    public const string Seccion = "AzureOpenAI";
    /// <summary>Endpoint del recurso (https://&lt;recurso&gt;.openai.azure.com).</summary>
    public string Endpoint { get; set; } = string.Empty;
    /// <summary>Llave del recurso (desarrollo). Si está vacía se usa DefaultAzureCredential.</summary>
    public string ApiKey { get; set; } = string.Empty;
    /// <summary>Nombre del despliegue del modelo con visión, p.ej. gpt-5.4-mini.</summary>
    public string Deployment { get; set; } = string.Empty;
}
