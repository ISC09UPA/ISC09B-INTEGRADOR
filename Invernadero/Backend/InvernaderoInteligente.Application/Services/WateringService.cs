using System.Globalization;
using InvernaderoInteligente.Domain.Entities;

public sealed class WateringService : IWateringService
{
    private const string Dispositivo = "invernadero-01";
    private const double LitrosPorSegundo = 0.027;
    private const int ManualMin = 5;
    private const int ManualMax = 120;
    private const int ManualPaso = 5;
    private const int ManualSegundos = 30;

    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-MX");

    private readonly IRiegoRepository _riego;
    private readonly IBusServices _bus;

    public WateringService(IRiegoRepository riego, IBusServices bus)
    {
        _riego = riego;
        _bus = bus;
    }

    public async Task<EstadoRiegoDto> ObtenerEstadoAsync(CancellationToken ct = default)
    {
        var config = await _riego.ObtenerConfiguracionAsync(ct);
        return AEstado(config);
    }

    public async Task<EstadoRiegoDto> AlternarAutomaticoAsync(bool automatico, CancellationToken ct = default)
    {
        var config = await _riego.ObtenerConfiguracionAsync(ct);
        config.automatico = automatico;
        await _riego.GuardarConfiguracionAsync(config, ct);
        return AEstado(config);
    }

    public async Task<EstadoRiegoDto> AjustarUmbralAsync(double umbral, CancellationToken ct = default)
    {
        var config = await _riego.ObtenerConfiguracionAsync(ct);
        config.umbral = Math.Min(Math.Max(umbral, config.umbralMin), config.umbralMax);
        await _riego.GuardarConfiguracionAsync(config, ct);
        return AEstado(config);
    }

    public async Task<(EstadoRiegoDto Estado, EventoRiegoDto Evento)> IniciarRiegoAsync(
        int segundos,
        CancellationToken ct = default)
    {
        var config = await _riego.ObtenerConfiguracionAsync(ct);

        if (config.bombaEstado == "regando")
            throw new InvalidOperationException("La bomba ya está regando.");
        if (config.bombaEstado == "desconectada")
            throw new InvalidOperationException("La bomba está desconectada.");

        var duracion = Math.Min(Math.Max(segundos, ManualMin), ManualMax);

        await _bus.EnviarComandoAsync(
            new ComandoDto(Dispositivo, "RIEGO", duracion.ToString(CultureInfo.InvariantCulture)),
            ct);

        var evento = new EventoRiego
        {
            tipo = "Manual",
            duracionSeg = duracion,
            litros = Math.Round(duracion * LitrosPorSegundo, 2),
            fecha = DateTime.Now
        };
        await _riego.GuardarEventoAsync(evento, ct);

        config.bombaEstado = "regando";
        config.segundosRestantes = duracion;
        await _riego.GuardarConfiguracionAsync(config, ct);

        return (AEstado(config), AEvento(evento));
    }

    public async Task<EstadoRiegoDto> DetenerRiegoAsync(CancellationToken ct = default)
    {
        var config = await _riego.ObtenerConfiguracionAsync(ct);

        await _bus.EnviarComandoAsync(new ComandoDto(Dispositivo, "DETENER"), ct);

        config.bombaEstado = "ready";
        config.segundosRestantes = 0;
        await _riego.GuardarConfiguracionAsync(config, ct);
        return AEstado(config);
    }

    public async Task<IReadOnlyList<EventoRiegoDto>> ObtenerEventosAsync(int mes, CancellationToken ct = default)
    {
        var eventos = await _riego.ObtenerEventosAsync(mes, ct);
        return eventos.Select(AEvento).ToArray();
    }

    public async Task<ConsumoDto> ObtenerConsumoAsync(CancellationToken ct = default)
    {
        var ahora = DateTime.Now;
        var eventos = await _riego.ObtenerEventosAsync(ahora.Month, ct);

        var total = Math.Round(eventos.Sum(e => e.litros), 1);

        var etiquetas = new[] { "L", "M", "X", "J", "V", "S", "D" };
        var dias = etiquetas
            .Select(etiqueta => new DiaConsumoDto(etiqueta, 0))
            .ToList();

        return new ConsumoDto(total, -12, dias);
    }

    private static EstadoRiegoDto AEstado(ConfiguracionRiego config) => new(
        config.automatico,
        config.umbral,
        config.umbralMin,
        config.umbralMax,
        ManualSegundos,
        ManualMin,
        ManualMax,
        ManualPaso,
        new BombaEstadoDto("Bomba principal", config.bombaEstado, config.segundosRestantes));

    private static EventoRiegoDto AEvento(EventoRiego evento) => new(
        $"e{evento.id_Evento}",
        evento.tipo,
        FormatearFecha(evento.fecha),
        evento.fecha.Month,
        $"{evento.duracionSeg} s",
        $"{evento.litros:F1} L");

    private static string FormatearFecha(DateTime fecha)
    {
        var hoy = DateTime.Now.Date;
        var fechaEvento = fecha.Date;
        if (fechaEvento == hoy)
            return $"Hoy, {fecha.ToString("HH:mm", Cultura)}";
        if (fechaEvento == hoy.AddDays(-1))
            return $"Ayer, {fecha.ToString("HH:mm", Cultura)}";
        return fecha.ToString("dd MMM, HH:mm", Cultura);
    }
}
