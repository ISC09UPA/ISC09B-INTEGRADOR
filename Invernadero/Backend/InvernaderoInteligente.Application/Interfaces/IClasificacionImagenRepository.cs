public interface IClasificacionImagenRepository
{
    Task GuardarAsync(ImageClassificationResultDto result, CancellationToken ct = default);
    Task<IReadOnlyList<ImageClassificationResultDto>> ObtenerUltimasAsync(int cantidad = 10, CancellationToken ct = default);
    Task<IReadOnlyList<ClasificacionDto>> ObtenerListaAsync(int cantidad = 20, CancellationToken ct = default);
}
