using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using EstacionamientoInteligente.Application.Interfaces.Externos;
using Microsoft.Extensions.Options;

namespace EstacionamientoInteligente.Infrastructure.Azure.Blob;

/// <summary>Sección <c>Azure:BlobStorage</c> de la configuración.</summary>
public sealed class OpcionesBlob
{
    public const string Seccion = "Azure:BlobStorage";

    /// <summary>Cadena de conexión de la cuenta de almacenamiento. Va en user-secrets, nunca en git.</summary>
    public string ConnectionString { get; set; } = "";

    public string Contenedor { get; set; } = "fotos-placas";

    /// <summary>Cuánto dura el enlace temporal que se le da a la app o a Vision para ver una foto.</summary>
    public int MinutosEnlace { get; set; } = 120;
}

/// <summary>
/// Guarda las fotos de las placas en Azure Blob Storage (contenedor <c>fotos-placas</c>).
/// La Raspberry sube sus fotos al mismo contenedor y manda solo el nombre por Service Bus.
/// </summary>
/// <remarks>
/// El contenedor es privado: nadie puede ver las fotos sin permiso. Para mostrarlas se genera
/// un enlace temporal (SAS) de solo lectura que vence en <see cref="OpcionesBlob.MinutosEnlace"/>.
/// </remarks>
public class AlmacenFotosBlob : IAlmacenFotos
{
    private readonly BlobContainerClient contenedor;
    private readonly TimeSpan duracionEnlace;

    public AlmacenFotosBlob(IOptions<OpcionesBlob> opciones)
    {
        var o = opciones.Value;
        contenedor = new BlobContainerClient(o.ConnectionString, o.Contenedor);
        duracionEnlace = TimeSpan.FromMinutes(o.MinutosEnlace);
    }

    public async Task<string> SubirAsync(Stream contenido, string tipoContenido)
    {
        var extension = tipoContenido == "image/png" ? ".png" : ".jpg";
        var nombre = $"app/{Guid.NewGuid():N}{extension}";

        await contenedor.GetBlobClient(nombre).UploadAsync(contenido, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = tipoContenido }
        });

        return nombre;
    }

    public string ObtenerUrl(string nombre)
    {
        // Firmado con la llave de la cuenta; no hace ninguna llamada a Azure.
        var permisos = new BlobSasBuilder(BlobSasPermissions.Read, DateTimeOffset.UtcNow.Add(duracionEnlace))
        {
            BlobContainerName = contenedor.Name,
            BlobName = nombre,
            Resource = "b"
        };
        return contenedor.GetBlobClient(nombre).GenerateSasUri(permisos).ToString();
    }
}
