using InvernaderoInteligente.Domain.Entities;

public interface IRiegoRepository
{
    Task<ConfiguracionRiego> ObtenerConfiguracionAsync(CancellationToken ct = default);
    Task GuardarConfiguracionAsync(ConfiguracionRiego config, CancellationToken ct = default);
    Task GuardarEventoAsync(EventoRiego evento, CancellationToken ct = default);
    Task<IReadOnlyList<EventoRiego>> ObtenerEventosAsync(int mes, CancellationToken ct = default);
}
