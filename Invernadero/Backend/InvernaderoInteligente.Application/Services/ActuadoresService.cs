using InvernaderoInteligente.Domain.Entities;

public sealed class ActuadoresService : IActuadoresService
{
    private const string Dispositivo = "invernadero-01";

    private readonly IRiegoRepository _riego;
    private readonly IBusServices _bus;

    public ActuadoresService(IRiegoRepository riego, IBusServices bus)
    {
        _riego = riego;
        _bus = bus;
    }

    public async Task<ActuadoresEstadoDto> ObtenerEstadoAsync(CancellationToken ct = default)
    {
        var config = await _riego.ObtenerConfiguracionAsync(ct);
        return AEstado(config);
    }

    public async Task<ActuadoresEstadoDto> AlternarLuzAsync(bool encendido, CancellationToken ct = default)
    {
        var config = await _riego.ObtenerConfiguracionAsync(ct);
        config.focoEncendido = encendido;
        await _riego.GuardarConfiguracionAsync(config, ct);

        await _bus.EnviarComandoAsync(
            new ComandoDto(Dispositivo, "LUZ", encendido ? "ON" : "OFF"),
            ct);

        return AEstado(config);
    }

    public async Task<ActuadoresEstadoDto> AlternarVentanasAsync(bool abiertas, CancellationToken ct = default)
    {
        var config = await _riego.ObtenerConfiguracionAsync(ct);
        config.ventanasAbiertas = abiertas;
        await _riego.GuardarConfiguracionAsync(config, ct);

        await _bus.EnviarComandoAsync(
            new ComandoDto(Dispositivo, "VENTANA", abiertas ? "ABRIR" : "CERRAR"),
            ct);

        return AEstado(config);
    }

    public async Task<ActuadoresEstadoDto> AlternarBombaAsync(bool encendida, CancellationToken ct = default)
    {
        var config = await _riego.ObtenerConfiguracionAsync(ct);

        if (encendida && config.bombaEstado == "desconectada")
            throw new InvalidOperationException("La bomba está desconectada.");

        await _bus.EnviarComandoAsync(
            new ComandoDto(Dispositivo, "BOMBA", encendida ? "ON" : "OFF"),
            ct);

        config.bombaEstado = encendida ? "regando" : "ready";
        config.segundosRestantes = 0;
        await _riego.GuardarConfiguracionAsync(config, ct);

        return AEstado(config);
    }

    private static ActuadoresEstadoDto AEstado(ConfiguracionRiego config) => new(
        config.focoEncendido,
        config.ventanasAbiertas,
        config.bombaEstado);
}
