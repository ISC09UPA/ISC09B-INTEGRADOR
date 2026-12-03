using Microsoft.Extensions.Logging;

/// <summary>
/// Implementación de respaldo de <see cref="ICustomVisionClient"/> para cuando
/// Custom Vision no está configurado. Evita que resolver el cliente falle al
/// construir el controlador de imágenes (lo que provocaba un 500 en
/// GET /api/images); si se intenta clasificar sin configuración se lanza un
/// error claro.
/// </summary>
public sealed class NullCustomVisionClient : ICustomVisionClient
{
    private readonly ILogger<NullCustomVisionClient> _log;

    public NullCustomVisionClient(ILogger<NullCustomVisionClient> log) => _log = log;

    public Task<IReadOnlyList<PredictionDto>> ClassifyAsync(Stream image, CancellationToken ct = default)
    {
        _log.LogWarning("Custom Vision no está configurado; no se puede clasificar la imagen.");
        throw new InvalidOperationException(
            "La clasificación de imágenes (Custom Vision) no está configurada. " +
            "Rellena CustomVision:Endpoint, PredictionKey, ProjectId y PublishedName.");
    }
}
