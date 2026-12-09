using CiudadInteligente.Application.Interfaces;

namespace CiudadInteligente.Infrastructure.Servicios.Local;

// LOCAL: guarda las fotos en wwwroot/uploads y las sirve como archivos estáticos.
// En Azure se usa AlmacenImagenesBlob (mismas referencias "incidentes/xxx.jpg").
public class AlmacenImagenesLocal : IAlmacenImagenes
{
    private readonly string _carpetaRaiz;

    public AlmacenImagenesLocal(string carpetaRaiz)
    {
        _carpetaRaiz = Path.GetFullPath(carpetaRaiz);
    }

    public async Task<string> GuardarAsync(Stream imagen, string carpeta, string extension, string contentType, CancellationToken ct = default)
    {
        var referencia = $"{Limpiar(carpeta)}/{Guid.NewGuid():N}{NormalizarExtension(extension)}";
        await EscribirAsync(imagen, referencia, ct);
        return referencia;
    }

    public async Task<string> ReemplazarAsync(Stream imagen, string ruta, string contentType, CancellationToken ct = default)
    {
        var referencia = string.Join('/', ruta.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Limpiar));
        await EscribirAsync(imagen, referencia, ct);
        return referencia;
    }

    public string? ObtenerUrl(string? referencia) =>
        string.IsNullOrWhiteSpace(referencia) ? null : $"/uploads/{referencia}";

    private async Task EscribirAsync(Stream imagen, string referencia, CancellationToken ct)
    {
        var ruta = Path.GetFullPath(Path.Combine(_carpetaRaiz, referencia.Replace('/', Path.DirectorySeparatorChar)));
        // nunca escribir fuera de la carpeta de uploads
        if (!ruta.StartsWith(_carpetaRaiz, StringComparison.Ordinal))
            throw new ArgumentException("Ruta de imagen no válida");

        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        var temporal = ruta + ".tmp";
        await using (var archivo = File.Create(temporal))
        {
            await imagen.CopyToAsync(archivo, ct);
        }
        File.Move(temporal, ruta, overwrite: true);
    }

    private static string NormalizarExtension(string extension)
    {
        var e = (extension ?? ".jpg").Trim().ToLowerInvariant();
        if (!e.StartsWith('.')) e = "." + e;
        return e is ".jpg" or ".jpeg" or ".png" or ".webp" ? e : ".jpg";
    }

    private static string Limpiar(string parte) =>
        new string(parte.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.').ToArray()).Replace("..", "");
}
