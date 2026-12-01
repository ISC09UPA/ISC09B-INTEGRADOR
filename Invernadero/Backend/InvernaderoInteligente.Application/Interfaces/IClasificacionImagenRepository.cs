public interface IClasificacionImagenRepository
{
    Task GuardarAsync(ImageClassificationResultDto result, CancellationToken ct = default);
    Task<IReadOnlyList<ImageClassificationResultDto>> ObtenerUltimasAsync(int cantidad = 10, CancellationToken ct = default);
}
