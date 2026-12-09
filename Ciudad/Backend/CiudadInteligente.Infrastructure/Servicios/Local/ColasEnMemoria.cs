using System.Threading.Channels;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Domain.Entities;

namespace CiudadInteligente.Infrastructure.Servicios.Local;

// LOCAL: colas en memoria que imitan a Service Bus dentro del mismo proceso.
// Así el flujo es el mismo que en Azure: la API solo ENCOLA y un consumidor en segundo plano PROCESA.
public class CanalTelemetria
{
    public Channel<string> Canal { get; } = Channel.CreateBounded<string>(new BoundedChannelOptions(10_000)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true
    });
}

public class CanalAlertas
{
    public Channel<int> Canal { get; } = Channel.CreateUnbounded<int>(new UnboundedChannelOptions { SingleReader = true });
}

public class ColaTelemetriaEnMemoria : IColaTelemetria
{
    private readonly CanalTelemetria _canal;
    public ColaTelemetriaEnMemoria(CanalTelemetria canal) => _canal = canal;

    public async Task EncolarAsync(string mensajeJson, CancellationToken ct = default) =>
        await _canal.Canal.Writer.WriteAsync(mensajeJson, ct);
}

public class PublicadorEventosEnMemoria : IPublicadorEventos
{
    private readonly CanalAlertas _canal;
    public PublicadorEventosEnMemoria(CanalAlertas canal) => _canal = canal;

    public async Task PublicarAlertaAsync(int alertaId, CancellationToken ct = default) =>
        await _canal.Canal.Writer.WriteAsync(alertaId, ct);
}

// En un microservicio que no consume la cola de alertas (y sin Service Bus) no hay a quién avisar:
// la alerta queda guardada y la app la ve al consultar /Alertas.
public class PublicadorEventosNulo : IPublicadorEventos
{
    public Task PublicarAlertaAsync(int alertaId, CancellationToken ct = default) => Task.CompletedTask;
}

// LOCAL: los comandos quedan "pendientes" en la tabla Comandos y la Raspberry/simulador
// los recoge con GET /Dispositivos/{deviceId}/comandos
public class EnviadorComandosLocal : IEnviadorComandos
{
    public bool EntregaDirecta => false;
    public Task<bool> EnviarAsync(Comando comando, CancellationToken ct = default) => Task.FromResult(false);
}
