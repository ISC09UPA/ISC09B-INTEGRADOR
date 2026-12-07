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
}

/// <summary>
/// Contrato de mensajes con la Raspberry Pi (ver ESTRUCTURA-BACKEND.md, sección 6).
/// El tipo de mensaje va en <c>Subject</c> y el contenido es JSON en camelCase.
/// Las fechas deben venir en UTC (terminan en <c>Z</c>).
/// </summary>
public static class MensajesMaqueta
{
    // eventos-maqueta (Pi → backend)
    public const string CajonCambio = "cajon.cambio";
    public const string PlumaVehiculo = "pluma.vehiculo";
    public const string PlumaEstado = "pluma.estado";

    // comandos-maqueta (backend → Pi)
    public const string PlumaRespuesta = "pluma.respuesta";
    public const string PlumaAbrir = "pluma.abrir";

    /// <summary>camelCase y sin importar mayúsculas al leer, igual que la API.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}

/// <summary><c>cajon.cambio</c>: un sensor IR cambió.</summary>
public sealed record CajonCambioMensaje(int Cajon, bool Ocupado, DateTimeOffset? Fecha);

/// <summary><c>pluma.vehiculo</c>: llegó un auto a la pluma y la Pi ya subió su foto a Blob.</summary>
public sealed record PlumaVehiculoMensaje(Guid SolicitudId, string FotoBlob, DateTimeOffset? Fecha);

/// <summary><c>pluma.estado</c>: la pluma se abrió o se cerró.</summary>
public sealed record PlumaEstadoMensaje(bool Abierta, DateTimeOffset? Fecha);

/// <summary><c>pluma.respuesta</c>: qué hacer con el auto de la foto <c>solicitudId</c>.</summary>
/// <param name="Accion">"abrir" o "negar".</param>
/// <param name="Tipo">"entrada" o "salida".</param>
public sealed record PlumaRespuestaMensaje(Guid SolicitudId, string Accion, string Tipo, string? Placa);

/// <summary><c>pluma.abrir</c>: abrir sin validar (apertura manual o escáner).</summary>
public sealed record PlumaAbrirMensaje(string? Motivo);
