public interface IWateringService
{
    Task<EstadoRiegoDto> ObtenerEstadoAsync(CancellationToken ct = default);
    Task<EstadoRiegoDto> AlternarAutomaticoAsync(bool automatico, CancellationToken ct = default);
    Task<EstadoRiegoDto> AjustarUmbralAsync(double umbral, CancellationToken ct = default);
    Task<(EstadoRiegoDto Estado, EventoRiegoDto Evento)> IniciarRiegoAsync(int segundos, CancellationToken ct = default);
    Task<EstadoRiegoDto> DetenerRiegoAsync(CancellationToken ct = default);
    Task<IReadOnlyList<EventoRiegoDto>> ObtenerEventosAsync(int mes, CancellationToken ct = default);
    Task<ConsumoDto> ObtenerConsumoAsync(CancellationToken ct = default);
}
