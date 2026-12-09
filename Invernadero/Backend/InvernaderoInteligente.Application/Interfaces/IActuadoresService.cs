public interface IActuadoresService
{
    Task<ActuadoresEstadoDto> ObtenerEstadoAsync(CancellationToken ct = default);
    Task<ActuadoresEstadoDto> AlternarLuzAsync(bool encendido, CancellationToken ct = default);
    Task<ActuadoresEstadoDto> AlternarVentanasAsync(bool abiertas, CancellationToken ct = default);
    Task<ActuadoresEstadoDto> AlternarBombaAsync(bool encendida, CancellationToken ct = default);
}
