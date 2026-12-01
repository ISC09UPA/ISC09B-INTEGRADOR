using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Options;

public sealed class BlobStorageService : IBlobStorageService
{
    private readonly BlobContainerClient _container;

    public BlobStorageService(IOptions<BlobStorageOptions> options)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.ConnectionString) || string.IsNullOrWhiteSpace(settings.ContainerName))
            throw new InvalidOperationException("Configure AzureBlob:ConnectionString y AzureBlob:ContainerName.");
        _container = new BlobContainerClient(settings.ConnectionString, settings.ContainerName);
    }

    public async Task<string> UploadPhotoAsync(Stream content, string fileName, string contentType, CancellationToken ct = default)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (extension is not (".jpg" or ".jpeg" or ".png" or ".webp"))
            throw new ArgumentException("Formato no permitido. Usa JPG, PNG o WEBP.", nameof(fileName));

        await _container.CreateIfNotExistsAsync(PublicAccessType.Blob, cancellationToken: ct);
        var blobName = $"foto_{Guid.NewGuid():N}{extension}";
        var blob = _container.GetBlobClient(blobName);
        var options = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
        };
        await blob.UploadAsync(content, options, ct);
        return blobName;
    }

    public async Task<bool> ExistsAsync(string blobName, CancellationToken ct = default) =>
        (await _container.GetBlobClient(blobName).ExistsAsync(ct)).Value;

    public async Task<Stream> OpenReadAsync(string blobName, CancellationToken ct = default) =>
        await _container.GetBlobClient(blobName).OpenReadAsync(cancellationToken: ct);

    public async Task<BlobPhotoInfo?> GetLatestPhotoAsync(CancellationToken ct = default)
    {
        var fotos = await ListAsync(ct);
        return fotos.OrderByDescending(f => f.LastModified).FirstOrDefault();
    }

    public async Task<IReadOnlyList<BlobPhotoInfo>> ListAsync(CancellationToken ct = default)
    {
        var fotos = new List<BlobPhotoInfo>();

        await foreach (var item in _container.GetBlobsAsync(
            traits: BlobTraits.None,
            states: BlobStates.None,
            prefix: null,
            cancellationToken: ct))
        {
            ct.ThrowIfCancellationRequested();

            var modified = item.Properties.LastModified;
            if (modified is null)
                continue;

            fotos.Add(new BlobPhotoInfo(item.Name, modified.Value));
        }

        return fotos;
    }

    public async Task<Uri> GetBlobUriAsync(string blobName, CancellationToken ct = default)
    {
        if (!await ExistsAsync(blobName, ct))
            throw new FileNotFoundException($"No existe el blob '{blobName}'.");
        return _container.GetBlobClient(blobName).Uri;
    }

    public async Task DeleteAsync(string blobName, CancellationToken ct = default) =>
        await _container.GetBlobClient(blobName).DeleteIfExistsAsync(cancellationToken: ct);
}
