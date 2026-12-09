using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Infrastructure.Configuracion;

namespace CiudadInteligente.Infrastructure.Servicios.Azure;

// AZURE: fotos en Blob Storage, contenedor PRIVADO "incidentes".
// En la base solo se guarda la ruta del blob (ej. "incidentes/abc.jpg");
// la app recibe un enlace SAS de solo lectura que caduca (60 min por defecto).
// Se activa con BLOB_CONNECTION_STRING (Cuenta de almacenamiento > Claves de acceso > key1).
public class AlmacenImagenesBlob : IAlmacenImagenes
{
    private readonly BlobContainerClient _contenedor;
    private readonly int _sasMinutos;
    private bool _verificado;

    public AlmacenImagenesBlob(ConfiguracionAzure config)
    {
        _contenedor = new BlobContainerClient(config.BlobConnectionString!, config.BlobContenedor);
        _sasMinutos = config.SasMinutos;
    }

    public async Task<string> GuardarAsync(Stream imagen, string carpeta, string extension, string contentType, CancellationToken ct = default)
    {
        var ext = extension.StartsWith('.') ? extension : "." + extension;
        var referencia = $"{carpeta.Trim('/')}/{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid():N}{ext}";
        await SubirAsync(imagen, referencia, contentType, ct);
        return referencia;
    }

    public async Task<string> ReemplazarAsync(Stream imagen, string ruta, string contentType, CancellationToken ct = default)
    {
        var referencia = ruta.Trim('/');
        await SubirAsync(imagen, referencia, contentType, ct);
        return referencia;
    }

    public string? ObtenerUrl(string? referencia)
    {
        if (string.IsNullOrWhiteSpace(referencia)) return null;
        var blob = _contenedor.GetBlobClient(referencia);
        if (!blob.CanGenerateSasUri) return blob.Uri.ToString();
        return blob.GenerateSasUri(BlobSasPermissions.Read, DateTimeOffset.UtcNow.AddMinutes(_sasMinutos)).ToString();
    }

    private async Task SubirAsync(Stream imagen, string referencia, string contentType, CancellationToken ct)
    {
        if (!_verificado)
        {
            // crea el contenedor (privado) si todavía no existe
            await _contenedor.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);
            _verificado = true;
        }

        var blob = _contenedor.GetBlobClient(referencia);
        await blob.UploadAsync(imagen, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
        }, ct);
    }
}
