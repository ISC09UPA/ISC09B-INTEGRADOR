public interface ILecturaRepository
{
    Task GuardarLecturasAsync(LoteLecturas lote, CancellationToken ct = default);
}
