using System.Text;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Infrastructure.Configuracion;
using CiudadInteligente.Infrastructure.Servicios.Azure;
using CiudadInteligente.Infrastructure.Servicios.Local;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CiudadInteligente.Infrastructure.Consumidores;

// ============================================================================
// Consumidores de colas (procesos en segundo plano).
// Cada mensaje se procesa en su propio "scope" (su propio DbContext).
// ============================================================================

// LOCAL: procesa la telemetría que llegó por HTTP (cola en memoria)
public class ConsumidorTelemetriaEnMemoria : BackgroundService
{
    private readonly CanalTelemetria _canal;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ConsumidorTelemetriaEnMemoria> _log;

    public ConsumidorTelemetriaEnMemoria(CanalTelemetria canal, IServiceScopeFactory scopes, ILogger<ConsumidorTelemetriaEnMemoria> log)
    {
        _canal = canal;
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _log.LogInformation("Consumidor de telemetría (cola en memoria) iniciado");
        await foreach (var json in _canal.Canal.Reader.ReadAllAsync(stoppingToken))
        {
            await ProcesadorMensajes.ProcesarTelemetriaAsync(_scopes, json, _log, stoppingToken);
        }
    }
}

// LOCAL: manda las notificaciones de las alertas (cola en memoria)
public class ConsumidorAlertasEnMemoria : BackgroundService
{
    private readonly CanalAlertas _canal;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ConsumidorAlertasEnMemoria> _log;

    public ConsumidorAlertasEnMemoria(CanalAlertas canal, IServiceScopeFactory scopes, ILogger<ConsumidorAlertasEnMemoria> log)
    {
        _canal = canal;
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var alertaId in _canal.Canal.Reader.ReadAllAsync(stoppingToken))
        {
            await ProcesadorMensajes.NotificarAlertaAsync(_scopes, alertaId, _log, stoppingToken);
        }
    }
}

// AZURE: lee una cola de Service Bus. Se usa para:
//  - "alertas" en el microservicio de alertas (siempre que haya Service Bus), y
//  - "telemetria" solo si se habilita Telemetria:ConsumirCola (alternativa a la Function App).
public abstract class ConsumidorServiceBus : BackgroundService
{
    private readonly ClienteServiceBus _bus;
    private readonly string _cola;
    protected readonly IServiceScopeFactory Scopes;
    protected readonly ILogger Log;
    private ServiceBusProcessor? _procesador;

    protected ConsumidorServiceBus(ClienteServiceBus bus, string cola, IServiceScopeFactory scopes, ILogger log)
    {
        _bus = bus;
        _cola = cola;
        Scopes = scopes;
        Log = log;
    }

    // true = completar el mensaje; false = abandonarlo para reintentar
    protected abstract Task<bool> ProcesarAsync(string cuerpo, CancellationToken ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _procesador = _bus.Cliente.CreateProcessor(_cola, new ServiceBusProcessorOptions
        {
            MaxConcurrentCalls = 1,                 // en orden y sin carreras al actualizar ConteoHora
            AutoCompleteMessages = false
        });

        _procesador.ProcessMessageAsync += async args =>
        {
            var cuerpo = Encoding.UTF8.GetString(args.Message.Body.ToArray());
            if (await ProcesarAsync(cuerpo, args.CancellationToken))
                await args.CompleteMessageAsync(args.Message, args.CancellationToken);
            else
                await args.AbandonMessageAsync(args.Message, cancellationToken: args.CancellationToken);
        };
        _procesador.ProcessErrorAsync += args =>
        {
            Log.LogError(args.Exception, "Error leyendo la cola {Cola} ({Origen})", _cola, args.ErrorSource);
            return Task.CompletedTask;
        };

        Log.LogInformation("Escuchando la cola de Service Bus '{Cola}'", _cola);
        await _procesador.StartProcessingAsync(stoppingToken);

        try { await Task.Delay(Timeout.Infinite, stoppingToken); }
        catch (TaskCanceledException) { }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_procesador != null)
        {
            await _procesador.StopProcessingAsync(cancellationToken);
            await _procesador.DisposeAsync();
        }
        await base.StopAsync(cancellationToken);
    }
}

public class ConsumidorAlertasServiceBus : ConsumidorServiceBus
{
    public ConsumidorAlertasServiceBus(ClienteServiceBus bus, ConfiguracionAzure config, IServiceScopeFactory scopes,
        ILogger<ConsumidorAlertasServiceBus> log) : base(bus, config.ColaAlertas, scopes, log) { }

    protected override async Task<bool> ProcesarAsync(string cuerpo, CancellationToken ct)
    {
        int alertaId;
        try
        {
            using var doc = JsonDocument.Parse(cuerpo);
            alertaId = doc.RootElement.GetProperty("alertaId").GetInt32();
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            Log.LogWarning("Mensaje de alerta con formato inválido descartado: {Cuerpo}", cuerpo);
            return true;
        }
        return await ProcesadorMensajes.NotificarAlertaAsync(Scopes, alertaId, Log, ct);
    }
}

public class ConsumidorTelemetriaServiceBus : ConsumidorServiceBus
{
    public ConsumidorTelemetriaServiceBus(ClienteServiceBus bus, ConfiguracionAzure config, IServiceScopeFactory scopes,
        ILogger<ConsumidorTelemetriaServiceBus> log) : base(bus, config.ColaTelemetria, scopes, log) { }

    protected override Task<bool> ProcesarAsync(string cuerpo, CancellationToken ct) =>
        ProcesadorMensajes.ProcesarTelemetriaAsync(Scopes, cuerpo, Log, ct);
}

// LOCAL: revisa cada minuto si la Raspberry dejó de mandar datos (en Azure lo hace la Function App con un timer)
public class MonitorDispositivoLocal : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<MonitorDispositivoLocal> _log;

    public MonitorDispositivoLocal(IServiceScopeFactory scopes, ILogger<MonitorDispositivoLocal> log)
    {
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ITelemetriaService>().RevisarConexionDispositivoAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogWarning(ex, "No se pudo revisar la conexión de la Raspberry");
            }
        }
    }
}

// Lógica compartida por todos los consumidores (y por la Function App)
public static class ProcesadorMensajes
{
    public static async Task<bool> ProcesarTelemetriaAsync(IServiceScopeFactory scopes, string json, ILogger log, CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var servicio = scope.ServiceProvider.GetRequiredService<ITelemetriaService>();
            var r = await servicio.ProcesarJsonAsync(json, ct);
            log.LogDebug("Telemetría: {Procesados} eventos, {Ignorados} ignorados", r.EventosProcesados, r.EventosIgnorados);
            return true;
        }
        catch (FormatException ex)
        {
            // un mensaje mal formado nunca se va a poder procesar: se descarta
            log.LogWarning("Mensaje de telemetría descartado: {Error}", ex.Message);
            return true;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Error procesando telemetría; se reintentará");
            return false;
        }
    }

    public static async Task<bool> NotificarAlertaAsync(IServiceScopeFactory scopes, int alertaId, ILogger log, CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var servicio = scope.ServiceProvider.GetRequiredService<IAlertaService>();
            await servicio.NotificarAsync(alertaId, ct);
            return true;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Error notificando la alerta {AlertaId}", alertaId);
            return false;
        }
    }
}
