using AlimentadorInteligente.Application.Abstractions;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;

namespace AlimentadorInteligente.Infrastructure.Storage;

/// <summary>
/// Genera URLs SAS para que la Pi suba fotos y el ESP32 descargue OTA sin exponer la cuenta.
/// Con llave de cuenta (Azurite) firma con la llave; con identidad administrada (Azure) usa una SAS de delegación de usuario.
/// </summary>
public class BlobStorageService(BlobServiceClient cliente) : IAlmacenamientoArchivos
{
    /// <summary>Azure permite hasta 7 días; se pide por 1 día y se renueva antes de que quede corta para la SAS más larga (1 h).</summary>
    private static readonly TimeSpan VigenciaLlave = TimeSpan.FromDays(1);
    private static readonly TimeSpan MargenRenovacion = TimeSpan.FromHours(2);

    private readonly Lock _candado = new();
    private UserDelegationKey? _llave;

    public Uri GenerarUrlSubida(string contenedor, string blobNombre, TimeSpan vigencia)
        => GenerarSas(contenedor, blobNombre, vigencia, BlobSasPermissions.Create | BlobSasPermissions.Write);

    public Uri GenerarUrlDescarga(string contenedor, string blobNombre, TimeSpan vigencia)
        => GenerarSas(contenedor, blobNombre, vigencia, BlobSasPermissions.Read);

    public async Task SubirAsync(string contenedor, string blobNombre, Stream contenido, CancellationToken ct = default)
    {
        var contenedorCliente = cliente.GetBlobContainerClient(contenedor);
        // El contenedor se crea solo si falta (identificaciones, ota o fotos-dudosas en una cuenta nueva)
        await contenedorCliente.CreateIfNotExistsAsync(cancellationToken: ct);

        var blob = contenedorCliente.GetBlobClient(blobNombre);
        var opciones = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = "application/octet-stream" }
        };
        await blob.UploadAsync(contenido, opciones, ct);
    }

    public async Task EliminarAsync(string contenedor, string blobNombre, CancellationToken ct = default)
    {
        var blob = cliente.GetBlobContainerClient(contenedor).GetBlobClient(blobNombre);
        await blob.DeleteIfExistsAsync(cancellationToken: ct);
    }

    private Uri GenerarSas(string contenedor, string blobNombre, TimeSpan vigencia, BlobSasPermissions permisos)
    {
        var blob = cliente.GetBlobContainerClient(contenedor).GetBlobClient(blobNombre);
        var expira = DateTimeOffset.UtcNow.Add(vigencia);

        // Cadena de conexión con AccountKey (Azurite o pruebas)
        if (blob.CanGenerateSasUri)
            return blob.GenerateSasUri(permisos, expira);

        // Identidad administrada: se firma con una llave de delegación de usuario
        var sas = new BlobSasBuilder
        {
            BlobContainerName = contenedor,
            BlobName = blobNombre,
            Resource = "b",
            StartsOn = DateTimeOffset.UtcNow.AddMinutes(-5),   // tolera relojes desfasados
            ExpiresOn = expira
        };
        sas.SetPermissions(permisos);

        return new BlobUriBuilder(blob.Uri)
        {
            Sas = sas.ToSasQueryParameters(LlaveDelegacion(), cliente.AccountName)
        }.ToUri();
    }

    private UserDelegationKey LlaveDelegacion()
    {
        lock (_candado)
        {
            if (_llave is null || _llave.SignedExpiresOn - DateTimeOffset.UtcNow < MargenRenovacion)
            {
                var inicio = DateTimeOffset.UtcNow.AddMinutes(-5);
                var opciones = new BlobGetUserDelegationKeyOptions(inicio.Add(VigenciaLlave)) { StartsOn = inicio };
                _llave = cliente.GetUserDelegationKey(opciones).Value;
            }
            return _llave;
        }
    }
}
