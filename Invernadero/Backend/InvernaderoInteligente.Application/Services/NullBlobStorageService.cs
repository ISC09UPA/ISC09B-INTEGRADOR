using Microsoft.Extensions.Logging;

/// <summary>
/// Implementación de respaldo de <see cref="IBlobStorageService"/> para cuando
/// Azure Blob Storage no está configurado (AzureBlob:ConnectionString vacío).
/// Evita que los endpoints de la galería fallen con 500 y tumben la carga
/// inicial del frontend: la galería simplemente aparece vacía.
/// </summary>
public sealed class NullBlobStorageService : IBlobStorageService
{
    private readonly ILogger<NullBlobStorageService> _log;

    public NullBlobStorageService(ILogger<NullBlobStorageService> log) => _log = log;

    public Task<string> UploadPhotoAsync(Stream content, string fileName, string contentType, CancellationToken ct = default)
    {
        _log.LogWarning("Blob Storage no está configurado; no se puede subir la imagen {Archivo}.", fileName);
        throw new InvalidOperationException(
            "El almacenamiento de imágenes (Azure Blob) no está configurado. " +
            "Rellena AzureBlob:ConnectionString en la configuración.");
    }

    public Task<bool> ExistsAsync(string blobName, CancellationToken ct = default) =>
        Task.FromResult(false);

    public Task<Stream> OpenReadAsync(string blobName, CancellationToken ct = default)
    {
        _log.LogWarning("Blob Storage no está configurado; no se puede leer {Blob}.", blobName);
        throw new FileNotFoundException($"No existe el blob '{blobName}'.");
    }

    public Task<BlobPhotoInfo?> GetLatestPhotoAsync(CancellationToken ct = default) =>
        Task.FromResult<BlobPhotoInfo?>(null);

    public Task<IReadOnlyList<BlobPhotoInfo>> ListAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<BlobPhotoInfo>>(Array.Empty<BlobPhotoInfo>());

    public Task<Uri> GetBlobUriAsync(string blobName, CancellationToken ct = default)
    {
        _log.LogWarning("Blob Storage no está configurado; no hay URI para {Blob}.", blobName);
        throw new FileNotFoundException($"No existe el blob '{blobName}'.");
    }

    public Task DeleteAsync(string blobName, CancellationToken ct = default)
    {
        _log.LogWarning("Blob Storage no está configurado; se omite el borrado de {Blob}.", blobName);
        return Task.CompletedTask;
    }
}
