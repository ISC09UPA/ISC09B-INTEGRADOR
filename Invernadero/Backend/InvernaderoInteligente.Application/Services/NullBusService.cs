using Microsoft.Extensions.Logging;

public sealed class NullBusService : IBusServices
{
    private readonly ILogger<NullBusService> _log;

    public NullBusService(ILogger<NullBusService> log) => _log = log;

    public Task EnviarComandoAsync(ComandoDto comando, CancellationToken ct = default)
    {
        _log.LogWarning(
            "Service Bus de comandos no configurado; se omite el comando {Comando} para {Dispositivo}.",
            comando.Comando,
            comando.Dispositivo);
        return Task.CompletedTask;
    }
}
