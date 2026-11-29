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
