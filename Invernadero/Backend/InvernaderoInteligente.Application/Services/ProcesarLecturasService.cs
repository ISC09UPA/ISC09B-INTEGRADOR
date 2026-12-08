using Microsoft.Extensions.Logging;

public class ProcesarLecturasService : IProcesarLecturasService
{
    private readonly ILogger<ProcesarLecturasService> _log;
    private readonly IMachinLearningService _machinLearning;
    private readonly IPrediccionRiegoRepository _predicciones;
    private readonly ILecturaRepository _lecturas;

    public ProcesarLecturasService(
        ILogger<ProcesarLecturasService> log,
        IMachinLearningService machinLearning,
        IPrediccionRiegoRepository predicciones,
        ILecturaRepository lecturas)
    {
        _log = log;
        _machinLearning = machinLearning;
        _predicciones = predicciones;
        _lecturas = lecturas;
    }

    public async Task ProcesarAsync(LoteLecturas lote, CancellationToken ct)
    {
        _log.LogInformation("Lote recibido de {d}: {n} macetas, temperatura {t} °C, nivel del tanque {nivel}",
            lote.Dispositivo, lote.Macetas.Count, lote.TemperaturaC, lote.NivelTanque);

        // Persiste las lecturas reales (temperatura, humedad ambiente y suelo)
        // para que el frontend pueda leerlas desde la tabla Lectura.
        await _lecturas.GuardarLecturasAsync(lote, ct);

        // El riego se hace de golpe para todo el invernadero, así que se
        // guarda UNA sola recomendación por lote (no una por maceta).
        const string todas = "Todas las macetas";

        var nivel = lote.NivelTanque.Trim().ToUpperInvariant();
        if (nivel is "VACIO" or "ERROR DE SENSOR")
        {
            var bloqueada = new PrediccionRiego(todas, "NO");
            await _predicciones.GuardarAsync(lote.Dispositivo, new[] { bloqueada }, ct);
            _log.LogInformation("Recomendación: NO REGAR (bloqueo por tanque {nivel}).", nivel);
            return;
        }

        if (!_machinLearning.IsConfigured)
        {
            _log.LogWarning("Azure ML no está configurado; se omite la predicción.");
            return;
        }

        var predicciones = await _machinLearning.PredecirRiegoAsync(lote, ct);
        var agregada = predicciones.Any(p => p.Regar == "SI")
            ? new PrediccionRiego(todas, "SI")
            : new PrediccionRiego(todas, "NO");
        await _predicciones.GuardarAsync(lote.Dispositivo, new[] { agregada }, ct);
        _log.LogInformation("Azure ML recomienda: {regar} regar.", agregada.Regar);
    }
}
