using System.Text.Json;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Application.Services;

// Crea los comandos para la Raspberry, los guarda en la bitácora (tabla Comandos)
// y los entrega por IoT Hub cuando está configurado.
public class ComandoService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IComandoRepository _comandos;
    private readonly IEnviadorComandos _enviador;
    private readonly IUnidadDeTrabajo _uow;
    private readonly IReloj _reloj;

    public ComandoService(IComandoRepository comandos, IEnviadorComandos enviador, IUnidadDeTrabajo uow, IReloj reloj)
    {
        _comandos = comandos;
        _enviador = enviador;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Comando> CrearYEnviarAsync(string deviceId, TipoComando tipo, object datos, int? usuarioId)
    {
        var comando = new Comando
        {
            DeviceId = deviceId,
            Tipo = tipo,
            Datos = JsonSerializer.Serialize(datos, Json),
            Estado = EstadoComando.Pendiente,
            UsuarioId = usuarioId,
            Fecha = _reloj.AhoraUtc,
            ActualizadoEn = _reloj.AhoraUtc
        };
        _comandos.Agregar(comando);
        await _uow.GuardarCambiosAsync();      // se guarda primero para tener Id

        try
        {
            if (await _enviador.EnviarAsync(comando))
            {
                comando.Estado = EstadoComando.Enviado;
                comando.ActualizadoEn = _reloj.AhoraUtc;
                await _uow.GuardarCambiosAsync();
            }
        }
        catch (Exception)
        {
            // (el detalle se registra en el log y en /salud: iotHubUltimoError)
            // Si IoT Hub falla, el comando queda "pendiente" y la Raspberry
            // lo puede recoger por HTTP (GET /Dispositivos/{id}/comandos)
        }

        return comando;
    }
}
