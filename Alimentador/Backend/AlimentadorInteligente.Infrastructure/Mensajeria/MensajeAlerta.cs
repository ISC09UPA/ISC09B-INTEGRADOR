using System.Text.Json;

namespace AlimentadorInteligente.Infrastructure.Mensajeria;

/// <summary>
/// Cuerpo del mensaje de la cola de alertas: {"alertaId":123}. Es lo único que viaja; el push y el
/// correo se resuelven en el consumidor para que el mensaje sea pequeño y la alerta siga en la base.
/// </summary>
public sealed record MensajeAlerta(int AlertaId)
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    public static BinaryData Codificar(int alertaId) => BinaryData.FromObjectAsJson(new MensajeAlerta(alertaId), Opciones);

    /// <summary>Id del mensaje; con la detección de duplicados evita notificar dos veces la misma alerta.</summary>
    public static string Id(int alertaId) => $"alerta-{alertaId}";

    /// <summary>Null si el cuerpo no es el JSON esperado; lanza JsonException si el cuerpo no es JSON.</summary>
    public static MensajeAlerta? Decodificar(BinaryData cuerpo) => cuerpo.ToObjectFromJson<MensajeAlerta>(Opciones);
}
