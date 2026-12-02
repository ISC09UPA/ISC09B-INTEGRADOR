using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using Microsoft.Extensions.Logging;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Infrastructure.Options;

namespace ProyectoInteligente.Infrastructure.Services;

public class AzureBlobStorageService : IBlobStorageService
{
    private readonly BlobContainerClient? _container;
    private readonly ILogger<AzureBlobStorageService> _logger;

    public AzureBlobStorageService(AzureBlobOptions options, ILogger<AzureBlobStorageService> logger)
    {
        _logger = logger;
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
        {
            _logger.LogWarning("AzureBlob:ConnectionString no esta configurada: las fotos no se guardaran en Blob.");
            return;
        }
        _container = new BlobContainerClient(options.ConnectionString, options.Container);
    }

    public async Task<string?> UploadAsync(Stream contenido, string contentType, string carpeta, CancellationToken ct = default)
    {
        if (_container == null) return null;
        try
        {
            await _container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);

            var (tipo, extension) = contentType switch
            {
                "image/png" => ("image/png", ".png"),
                "image/bmp" => ("image/bmp", ".bmp"),
                _ => ("image/jpeg", ".jpg")
            };
            var nombre = $"{carpeta}/{DateTime.UtcNow:yyyy/MM/dd}/{Guid.NewGuid():N}{extension}";

            await _container.GetBlobClient(nombre).UploadAsync(
                contenido, new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = tipo } }, ct);
            return nombre;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo subir el archivo a Blob Storage");
            return null;
        }
    }

    public string? GetReadUrl(string? blobName, TimeSpan vigencia)
    {
        if (string.IsNullOrEmpty(blobName)) return null;
        if (blobName.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return blobName;
        if (_container == null) return null;

        var blob = _container.GetBlobClient(blobName);
        return blob.CanGenerateSasUri
            ? blob.GenerateSasUri(BlobSasPermissions.Read, DateTimeOffset.UtcNow.Add(vigencia)).ToString()
            : null;
    }
}
