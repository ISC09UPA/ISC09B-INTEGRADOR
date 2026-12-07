using System.Text.Json;

namespace EstacionamientoInteligente.Infrastructure.Azure.ServiceBus;

/// <summary>Sección <c>Azure:ServiceBus</c> de la configuración.</summary>
public sealed class OpcionesServiceBus
{
    public const string Seccion = "Azure:ServiceBus";

    /// <summary>Cadena de conexión del namespace. Va en user-secrets, nunca en git.</summary>
    public string ConnectionString { get; set; } = "";

    /// <summary>Pi → backend.</summary>
    public string ColaEventos { get; set; } = "eventos-maqueta";

    /// <summary>Backend → Pi.</summary>
    public string ColaComandos { get; set; } = "comandos-maqueta";

    /// <summary>
    /// La Pi actual no avisa cuándo sube o baja la pluma: la sube al recibir "abrir" y la baja
    /// sola a los 3 s. Con <c>true</c> el backend registra eso mismo para que la app lo muestre.
    /// Si algún día la Pi manda el evento <c>pluma</c>, se pone en <c>false</c>.
    /// </summary>
    public bool InferirEstadoPluma { get; set; } = true;

    /// <summary>Cuánto tiempo se muestra la pluma abierta (los 3 s de la Pi más un margen).</summary>
    public int SegundosPlumaAbierta { get; set; } = 5;
}

/// <summary>
/// Contrato de mensajes con la Raspberry Pi, tal como lo manda el programa <c>estacionamiento.py</c>
/// que ya está grabado en la tarjeta (ver ESTRUCTURA-BACKEND.md, sección 6).
/// </summary>
/// <remarks>
/// El tipo de mensaje va dentro del JSON, en el campo <c>evento</c>. Los nombres van en
/// snake_case como en Python (<c>id_evento</c>) y las fechas en UTC (campo <c>hora</c>).
/// </remarks>
public static class MensajesMaqueta
{
    // eventos-maqueta (Pi → backend), valor del campo "evento"
    public const string Cajones = "cajones";
    public const string Acceso = "acceso";
    /// <summary>Opcional: la Pi actual no lo manda, pero el backend lo entiende si algún día lo agrega.</summary>
    public const string Pluma = "pluma";

    // comandos-maqueta (backend → Pi), en Subject
    public const string RespuestaAcceso = "acceso.respuesta";
    public const string AbrirPluma = "pluma.abrir";

    /// <summary>snake_case como en Python; al leer no importan mayúsculas.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };
}

/// <summary>Solo para saber qué tipo de mensaje es antes de leerlo completo.</summary>
public sealed record EventoMaqueta(string? Evento);

/// <summary>
/// <c>cajones</c>: la Pi manda el estado de los 4 cajones cada vez que alguno cambia
/// (y una vez al arrancar). Los que no cambiaron el backend los ignora.
/// </summary>
public sealed record CajonesMensaje(List<EstadoCajonMensaje>? Cajones, DateTimeOffset? Hora);

public sealed record EstadoCajonMensaje(int Numero, bool Ocupado);

/// <summary>
/// <c>acceso</c>: llegó un auto a la pluma y la Pi ya subió su foto a Blob.
/// <c>id_evento</c> también viaja como CorrelationId y debe regresar igual en la respuesta.
/// </summary>
/// <param name="Libres">Lo que cuenta la Pi; solo informativo, el backend usa su propia base.</param>
public sealed record AccesoMensaje(Guid? IdEvento, string? Foto, DateTimeOffset? Hora, int? Libres);

/// <summary><c>pluma</c> (opcional): la pluma se abrió o se cerró.</summary>
public sealed record PlumaMensaje(bool Abierta, DateTimeOffset? Hora);

/// <summary>
/// Respuesta a un <c>acceso</c>. La Pi solo lee <c>accion</c> ("abrir" o "negar") y
/// <c>tipo</c> ("entrada" o "salida"); lo demás es para el registro.
/// </summary>
public sealed record RespuestaAccesoMensaje(Guid IdEvento, string Accion, string Tipo, string? Placa, string Motivo);

/// <summary>Abrir después de un paso registrado con el escáner de la app. La Pi actual no la escucha.</summary>
public sealed record AbrirPlumaMensaje(string Comando, string? Motivo);
