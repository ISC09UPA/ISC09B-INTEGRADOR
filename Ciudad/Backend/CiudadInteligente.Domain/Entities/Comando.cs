using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Domain.Entities;

// Tabla Comandos: bitácora de órdenes enviadas a la Raspberry (modo, control manual,
// emergencia, plan adaptativo). En Azure viajan por IoT Hub (mensajes de la nube al dispositivo);
// en local la Raspberry/simulador los consulta por HTTP.
public class Comando
{
    public int Id { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    public TipoComando Tipo { get; set; }
    public string Datos { get; set; } = "{}";     // JSON con los parámetros
    public EstadoComando Estado { get; set; } = EstadoComando.Pendiente;
    public int? UsuarioId { get; set; }            // quién lo ordenó (null = el sistema)
    public DateTime ActualizadoEn { get; set; } = DateTime.UtcNow;
}
