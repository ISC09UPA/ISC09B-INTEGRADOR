using AlimentadorInteligente.Application.DTOs;

namespace AlimentadorInteligente.Application.Abstractions;

/// <summary>
/// Reconoce especie, raza y cuidados de la mascota de una foto (Azure OpenAI con visión). Está detrás de
/// una interfaz para que la aplicación no dependa del SDK y las pruebas usen un doble.
/// </summary>
public interface IIdentificadorMascotas
{
    /// <summary>
    /// Devuelve la identificación sin <see cref="IdentificacionDto.FotoUrl"/> (la firma el servicio que
    /// guarda la foto). Lanza <see cref="Exceptions.ServicioNoDisponibleException"/> si no está configurado
    /// o si la llamada falla.
    /// </summary>
    Task<IdentificacionDto> IdentificarAsync(byte[] imagen, string tipoContenido, CancellationToken ct = default);
}
