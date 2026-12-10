using AlimentadorInteligente.Application.Abstractions;
using AlimentadorInteligente.Application.DTOs;
using AlimentadorInteligente.Application.Exceptions;
using AlimentadorInteligente.Application.Interfaces;
using FluentValidation;
using FluentValidation.Results;

namespace AlimentadorInteligente.Application.Services;

/// <summary>
/// Identificación de la mascota a partir de una foto. Guarda la imagen en Blob Storage (para mostrarla en
/// la app) y delega el reconocimiento en <see cref="IIdentificadorMascotas"/>.
/// </summary>
public class IdentificacionService(
    IIdentificadorMascotas identificador, IAlmacenamientoArchivos archivos, IUsuarioActual usuario) : IIdentificacionService
{
    private static readonly string[] TiposValidos = ["image/jpeg", "image/png"];

    public async Task<IdentificacionDto> IdentificarAsync(
        Stream foto, string tipoContenido, long tamano, CancellationToken ct = default)
    {
        var tipo = (tipoContenido ?? string.Empty).Trim().ToLowerInvariant();
        if (!TiposValidos.Contains(tipo))
            throw new ValidationException([new ValidationFailure("foto", "La foto debe ser una imagen JPEG o PNG.")]);
        if (tamano <= 0)
            throw new ValidationException([new ValidationFailure("foto", "La foto está vacía.")]);
        if (tamano > Constantes.MaxTamanoFotoIdentificacion)
            throw new ValidationException([new ValidationFailure("foto",
                $"La foto supera el máximo de {Constantes.MaxTamanoFotoIdentificacion / (1024 * 1024)} MB.")]);

        // El modelo necesita los bytes completos y el blob se sube antes de responder, así que se copia
        // a memoria (la foto ya viene limitada a 5 MB)
        using var memoria = new MemoryStream();
        await foto.CopyToAsync(memoria, ct);
        var imagen = memoria.ToArray();

        var blobNombre = $"{usuario.Id}/{Guid.NewGuid()}.{Extension(tipo)}";
        using var contenido = new MemoryStream(imagen);
        await archivos.SubirAsync(Constantes.ContenedorIdentificaciones, blobNombre, contenido, ct);

        var identificacion = await identificador.IdentificarAsync(imagen, tipo, ct);
        var url = archivos.GenerarUrlDescarga(
            Constantes.ContenedorIdentificaciones, blobNombre, Constantes.VigenciaUrlFoto);
        return identificacion with { FotoUrl = url.ToString() };
    }

    private static string Extension(string tipo) => tipo == "image/png" ? "png" : "jpg";
}
