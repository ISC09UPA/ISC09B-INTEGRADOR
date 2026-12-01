using Microsoft.Extensions.Logging;

public class ProcesarLecturasService : IProcesarLecturasService
{
    private readonly ILogger<ProcesarLecturasService> _log;
    private readonly IMachinLearningService _machinLearning;
    private readonly IPrediccionRiegoRepository _predicciones;

    public ProcesarLecturasService(
        ILogger<ProcesarLecturasService> log,
        IMachinLearningService machinLearning,
        IPrediccionRiegoRepository predicciones)
    {
        _log = log;
        _machinLearning = machinLearning;
        _predicciones = predicciones;
    }

    public async Task ProcesarAsync(LoteLecturas lote, CancellationToken ct)
    {
        _log.LogInformation("Lote recibido de {d}: {n} macetas, temperatura {t} °C, nivel del tanque {nivel}",
            lote.Dispositivo, lote.Macetas.Count, lote.TemperaturaC, lote.NivelTanque);

        var nivel = lote.NivelTanque.Trim().ToUpperInvariant();
        if (nivel is "VACIO" or "ERROR DE SENSOR")
        {
            var bloqueadas = lote.Macetas
                .Select(maceta => new PrediccionRiego(maceta.Maceta, "NO"))
                .ToArray();
            await _predicciones.GuardarAsync(lote.Dispositivo, bloqueadas, ct);
            foreach (var prediccion in bloqueadas)
                _log.LogInformation("Recomendación para {maceta}: NO REGAR (bloqueo por tanque {nivel}).", prediccion.Maceta, nivel);
            return;
        }

        if (!_machinLearning.IsConfigured)
        {
            _log.LogWarning("Azure ML no está configurado; se omite la predicción.");
            return;
        }

        var predicciones = await _machinLearning.PredecirRiegoAsync(lote, ct);
        await _predicciones.GuardarAsync(lote.Dispositivo, predicciones, ct);
        foreach (var prediccion in predicciones)
            _log.LogInformation("Azure ML recomienda para {maceta}: {regar} regar.", prediccion.Maceta, prediccion.Regar);
    }
}
