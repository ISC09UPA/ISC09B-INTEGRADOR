using System.ClientModel;
using System.Text.Json;
using AlimentadorInteligente.Application.Abstractions;
using AlimentadorInteligente.Application.DTOs;
using AlimentadorInteligente.Application.Exceptions;
using AlimentadorInteligente.Infrastructure.Options;
using Azure;
using Azure.AI.OpenAI;
using Azure.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenAI.Chat;

namespace AlimentadorInteligente.Infrastructure.IA;

/// <summary>
/// Identifica la mascota de una foto con un despliegue de Azure OpenAI con visión. Pide la respuesta como
/// JSON estricto (structured outputs) para no interpretar texto libre y limita los textos para que la app
/// los pueda mostrar tal cual.
/// </summary>
public class AzureOpenAIIdentificador(IOptions<AzureOpenAIOptions> opciones, ILogger<AzureOpenAIIdentificador> logger)
    : IIdentificadorMascotas
{
    private const string MensajeSinConfiguracion = "La identificación de mascotas no está disponible en este momento.";
    private const string MensajeSinRespuesta = "No se pudo identificar la foto";
    private const int MaxTexto = 400;
    private const int MaxCuidados = 4;

    private const string Instrucciones = """
        Eres un experto en mascotas. Analizas la foto que manda el usuario y respondes en español.
        Si en la foto hay un perro o un gato, esMascota es true: indica la especie y la raza más probable
        ("Mestizo" si no se distingue), el tamaño (Pequeño, Mediano o Grande), el tipo de alimento con
        porciones orientativas, el origen y ambiente ideal, el temperamento típico y hasta 4 cuidados breves.
        Si no hay perro ni gato, esMascota es false, especie es "Otro" y raza, tamaño, alimentación, hábitat
        y temperamento son null; cuidados queda vacío.
        Cada texto es una sola frase de menos de 200 caracteres. No inventes datos que no se vean en la foto.
        Responde únicamente con el JSON del esquema.
        """;

    private const string Esquema = """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["esMascota", "especie", "raza", "confianza", "tamano", "alimentacion", "habitat", "temperamento", "cuidados"],
          "properties": {
            "esMascota": { "type": "boolean", "description": "true solo si la foto muestra un perro o un gato" },
            "especie": { "type": "string", "enum": ["Perro", "Gato", "Otro"] },
            "raza": { "type": ["string", "null"], "description": "Raza concreta o Mestizo; null si no es mascota" },
            "confianza": { "type": "number", "description": "Entre 0 y 1" },
            "tamano": { "type": ["string", "null"], "description": "Pequeño, Mediano o Grande; null si no se distingue" },
            "alimentacion": { "type": ["string", "null"], "description": "Tipo de alimento y porciones orientativas" },
            "habitat": { "type": ["string", "null"], "description": "Origen y ambiente ideal" },
            "temperamento": { "type": ["string", "null"], "description": "Temperamento típico" },
            "cuidados": { "type": "array", "items": { "type": "string" }, "description": "Hasta 4 cuidados breves" }
          }
        }
        """;

    private readonly ChatClient? _chat = CrearCliente(opciones.Value);

    public async Task<IdentificacionDto> IdentificarAsync(byte[] imagen, string tipoContenido, CancellationToken ct = default)
    {
        if (_chat is null)
        {
            logger.LogWarning("Azure OpenAI no está configurado (AzureOpenAI:Endpoint y AzureOpenAI:Deployment).");
            throw new ServicioNoDisponibleException(MensajeSinConfiguracion);
        }

        ChatMessage[] mensajes =
        [
            new SystemChatMessage(Instrucciones),
            new UserChatMessage(
                ChatMessageContentPart.CreateTextPart("Identifica a la mascota de esta foto."),
                ChatMessageContentPart.CreateImagePart(BinaryData.FromBytes(imagen), tipoContenido))
        ];
        var opcionesChat = new ChatCompletionOptions
        {
            // Sin Temperature: los modelos de razonamiento (familia GPT-5, el que permite Azure for Students)
            // la rechazan con 400 si no es 1. El esquema JSON estricto ya acota la respuesta.
            ResponseFormat = ChatResponseFormat.CreateJsonSchemaFormat(
                "identificacion_mascota", BinaryData.FromString(Esquema),
                "Especie, raza, cuidados y datos básicos de la mascota de la foto", jsonSchemaIsStrict: true)
        };

        try
        {
            var respuesta = await _chat.CompleteChatAsync(mensajes, opcionesChat, ct);
            var contenido = respuesta.Value.Content;
            var texto = contenido.Count > 0 ? contenido[0].Text : null;
            if (string.IsNullOrWhiteSpace(texto)) throw new ServicioNoDisponibleException(MensajeSinRespuesta);

            return ADto(texto);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // El cliente cerró la petición: no es una falla del servicio
            throw;
        }
        catch (Exception ex) when (ex is RequestFailedException or ClientResultException or HttpRequestException
                                       or JsonException or TaskCanceledException or TimeoutException)
        {
            logger.LogWarning(ex, "Azure OpenAI no pudo identificar la mascota");
            throw new ServicioNoDisponibleException(MensajeSinRespuesta);
        }
    }

    /// <summary>Llave del recurso (desarrollo) → DefaultAzureCredential (identidad administrada) → sin cliente.</summary>
    private static ChatClient? CrearCliente(AzureOpenAIOptions opciones)
    {
        if (string.IsNullOrWhiteSpace(opciones.Endpoint) || string.IsNullOrWhiteSpace(opciones.Deployment))
            return null;

        var endpoint = new Uri(opciones.Endpoint);
        var cliente = !string.IsNullOrWhiteSpace(opciones.ApiKey)
            ? new AzureOpenAIClient(endpoint, new ApiKeyCredential(opciones.ApiKey))
            : new AzureOpenAIClient(endpoint, new DefaultAzureCredential());
        return cliente.GetChatClient(opciones.Deployment);
    }

    /// <summary>
    /// Del JSON a DTO. Se lee propiedad por propiedad en vez de deserializar a un tipo para que un campo
    /// ausente o con otro tipo no tumbe la respuesta: se completa con null.
    /// </summary>
    private static IdentificacionDto ADto(string texto)
    {
        using var documento = JsonDocument.Parse(texto);
        var raiz = documento.RootElement;

        var esMascota = raiz.TryGetProperty("esMascota", out var mascota) && mascota.ValueKind == JsonValueKind.True;
        var confianza = Math.Round(Math.Clamp(Numero(raiz, "confianza") ?? 0, 0, 1), 2);
        if (!esMascota)
            return new(false, "Otro", null, confianza, null, null, null, null, [], null);

        return new(true, EspecieDe(Cadena(raiz, "especie")), Texto(Cadena(raiz, "raza")), confianza,
            TamanoDe(Cadena(raiz, "tamano")), Texto(Cadena(raiz, "alimentacion")), Texto(Cadena(raiz, "habitat")),
            Texto(Cadena(raiz, "temperamento")), CuidadosDe(raiz), null);
    }

    private static string? Cadena(JsonElement raiz, string nombre)
        => raiz.TryGetProperty(nombre, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;

    private static double? Numero(JsonElement raiz, string nombre)
        => raiz.TryGetProperty(nombre, out var valor) && valor.ValueKind == JsonValueKind.Number ? valor.GetDouble() : null;

    private static string EspecieDe(string? especie) => especie?.Trim().ToLowerInvariant() switch
    {
        "perro" => "Perro",
        "gato" => "Gato",
        _ => "Otro"
    };

    private static string? TamanoDe(string? tamano) => tamano?.Trim().ToLowerInvariant() switch
    {
        "pequeño" or "pequeno" => "Pequeño",
        "mediano" => "Mediano",
        "grande" => "Grande",
        _ => null
    };

    /// <summary>Una sola frase corta: el DTO se muestra tal cual en la app.</summary>
    private static string? Texto(string? valor)
    {
        var limpio = valor?.Trim();
        if (string.IsNullOrEmpty(limpio)) return null;
        return limpio.Length <= MaxTexto ? limpio : limpio[..MaxTexto];
    }

    private static IReadOnlyList<string> CuidadosDe(JsonElement raiz)
        => raiz.TryGetProperty("cuidados", out var cuidados) && cuidados.ValueKind == JsonValueKind.Array
            ? cuidados.EnumerateArray().Select(c => Texto(c.GetString())).OfType<string>().Take(MaxCuidados).ToList()
            : [];
}
