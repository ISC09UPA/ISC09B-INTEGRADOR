public interface IPrediccionRiegoRepository
{
    Task GuardarAsync(string dispositivo, IReadOnlyList<PrediccionRiego> predicciones, CancellationToken ct = default);
    Task<IReadOnlyList<PrediccionRegistroDto>> ObtenerUltimasAsync(int cantidad = 20, CancellationToken ct = default);
}
