using System.Text;
using System.Text.Json;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Domain;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Infrastructure.Configuracion;
using Microsoft.Azure.Devices;
using Microsoft.Extensions.Logging;

namespace CiudadInteligente.Infrastructure.Servicios.Azure;

// AZURE: manda los comandos a la Raspberry como mensajes "de la nube al dispositivo" de IoT Hub.
// Si la Raspberry está sin internet, IoT Hub guarda el mensaje y se lo entrega al reconectar
// (por eso se le pone caducidad de 1 hora).
// Se activa con IOTHUB_SERVICE_CONNECTION_STRING
// (IoT Hub > Directivas de acceso compartido > "service" > Cadena de conexión principal).
//
// Usa AMQP sobre WebSockets (puerto 443): App Service y las Functions cortan las conexiones
// AMQP directas (puerto 5671) con el error "The AMQP object ... is aborted".
// Si la conexión se cae, se vuelve a crear el cliente y se reintenta una vez.
public sealed class EnviadorComandosIoTHub : IEnviadorComandos, IDisposable
{
    private readonly string _conexion;
    private readonly ILogger<EnviadorComandosIoTHub> _log;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private ServiceClient? _cliente;

    // Último envío y último error (se muestran en /salud para diagnosticar)
    public static string? UltimoError { get; private set; }
    public static string? UltimoEnvio { get; private set; }

    public EnviadorComandosIoTHub(ConfiguracionAzure config, ILogger<EnviadorComandosIoTHub> log)
    {
        _conexion = config.IoTHubServiceConnectionString!;
        _log = log;
    }

    public bool EntregaDirecta => true;

    public async Task<bool> EnviarAsync(Comando comando, CancellationToken ct = default)
    {
        var cuerpo = JsonSerializer.Serialize(new
        {
            id = comando.Id,
            tipo = CodigosDb.ACodigo(comando.Tipo),
            datos = JsonDocument.Parse(comando.Datos).RootElement,
            fecha = comando.Fecha
        });

        await _candado.WaitAsync(ct);
        try
        {
            for (int intento = 1; ; intento++)
            {
                try
                {
                    _cliente ??= ServiceClient.CreateFromConnectionString(_conexion, TransportType.Amqp_WebSocket_Only);

                    using var mensaje = new Message(Encoding.UTF8.GetBytes(cuerpo))
                    {
                        MessageId = $"comando-{comando.Id}",
                        ExpiryTimeUtc = DateTime.UtcNow.AddHours(1)
                    };
                    mensaje.Properties["tipo"] = CodigosDb.ACodigo(comando.Tipo);
                    mensaje.Properties["comandoId"] = comando.Id.ToString();

                    await _cliente.SendAsync(comando.DeviceId, mensaje, TimeSpan.FromSeconds(20));
                    UltimoEnvio = $"{DateTime.UtcNow:HH:mm:ss} UTC comando #{comando.Id}";
                    return true;
                }
                catch (Exception ex)
                {
                    // conexión rota: se descarta el cliente para crear uno nuevo
                    try { _cliente?.Dispose(); } catch { /* ya estaba cerrado */ }
                    _cliente = null;

                    if (intento < 2)
                    {
                        _log.LogWarning("IoT Hub: reintentando el comando {Id} ({Error})", comando.Id, ex.Message);
                        continue;
                    }

                    UltimoError = $"{DateTime.UtcNow:HH:mm:ss} UTC {ex.GetType().Name}: {ex.Message}";
                    _log.LogError(ex, "No se pudo enviar el comando {Id} por IoT Hub; queda pendiente para la consulta HTTP", comando.Id);
                    throw;
                }
            }
        }
        finally
        {
            _candado.Release();
        }
    }

    public void Dispose()
    {
        _cliente?.Dispose();
        _candado.Dispose();
    }
}
