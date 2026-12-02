namespace ProyectoInteligente.Application.Interfaces;

public interface IBlobStorageService
{
    Task<string?> UploadAsync(Stream contenido, string contentType, string carpeta, CancellationToken ct = default);

    string? GetReadUrl(string? blobName, TimeSpan vigencia);
}
