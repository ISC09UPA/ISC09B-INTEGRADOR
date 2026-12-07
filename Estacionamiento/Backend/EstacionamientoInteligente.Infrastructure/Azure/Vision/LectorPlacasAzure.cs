using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using Azure;
using Azure.AI.Vision.ImageAnalysis;
using EstacionamientoInteligente.Application.Interfaces.Externos;
using EstacionamientoInteligente.Domain.Enums;
using EstacionamientoInteligente.Domain.ValueObjects;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EstacionamientoInteligente.Infrastructure.Azure.Vision;

/// <summary>Sección <c>Azure:ComputerVision</c>: lectura de texto (OCR) para la placa.</summary>
public sealed class OpcionesComputerVision
{
    public const string Seccion = "Azure:ComputerVision";

    /// <summary>Por ejemplo <c>https://mi-recurso.cognitiveservices.azure.com/</c>.</summary>
    public string Endpoint { get; set; } = "";

    /// <summary>Va en user-secrets, nunca en git.</summary>
    public string Key { get; set; } = "";

    public bool Configurado => !string.IsNullOrWhiteSpace(Endpoint) && !string.IsNullOrWhiteSpace(Key);
}

/// <summary>Sección <c>Azure:CustomVision</c>: clasificador del tipo de vehículo. Es opcional.</summary>
public sealed class OpcionesCustomVision
{
    public const string Seccion = "Azure:CustomVision";

    public string PredictionEndpoint { get; set; } = "";
    public string PredictionKey { get; set; } = "";
    public string ProjectId { get; set; } = "";

    /// <summary>Nombre con el que se publicó la iteración entrenada.</summary>
    public string PublishedName { get; set; } = "";

    public bool Configurado =>
        !string.IsNullOrWhiteSpace(PredictionEndpoint) && !string.IsNullOrWhiteSpace(PredictionKey) &&
        !string.IsNullOrWhiteSpace(ProjectId) && !string.IsNullOrWhiteSpace(PublishedName);
}

/// <summary>
/// Lee la placa con Computer Vision (Image Analysis 4.0, función Read) y, si está configurado,
/// el tipo de vehículo con Custom Vision. Las dos partes son independientes: si falta una
/// (o Azure falla), esa parte regresa "no legible" o <see cref="TipoVehiculo.Desconocido"/>
/// y el paso por la pluma sigue normal, con su alerta para corregir a mano.
/// </summary>
/// <remarks>
/// Azure descarga la foto desde <paramref name="fotoUrl"/>, así que tiene que ser una URL pública
/// o con SAS: funciona con las fotos de Blob Storage, no con las de la carpeta local.
/// </remarks>
public class LectorPlacasAzure(
    IOptions<OpcionesComputerVision> vision,
    IOptions<OpcionesCustomVision> custom,
    IHttpClientFactory http,
    ILogger<LectorPlacasAzure> logger) : ILectorPlacas
{
    /// <summary>Por debajo de esta probabilidad, Custom Vision no está seguro y el tipo queda Desconocido.</summary>
    private const double ProbabilidadMinimaTipo = 0.5;

    private readonly ImageAnalysisClient? ocr = vision.Value.Configurado
        ? new ImageAnalysisClient(new Uri(vision.Value.Endpoint), new AzureKeyCredential(vision.Value.Key))
        : null;

    public async Task<LecturaFoto> LeerAsync(string fotoUrl)
    {
        // Las dos llamadas a Azure van al mismo tiempo para que el auto espere menos en la pluma.
        var placa = LeerPlacaAsync(fotoUrl);
        var tipo = LeerTipoAsync(fotoUrl);
        await Task.WhenAll(placa, tipo);

        var (texto, confianza) = placa.Result;
        return new LecturaFoto(texto, confianza, tipo.Result);
    }

    private async Task<(string? Placa, double Confianza)> LeerPlacaAsync(string fotoUrl)
    {
        if (ocr is null)
            return (null, 0);

        try
        {
            var resultado = await ocr.AnalyzeAsync(new Uri(fotoUrl), VisualFeatures.Read);
            var lineas = resultado.Value.Read?.Blocks.SelectMany(b => b.Lines).ToList() ?? [];

            // La foto puede traer otros textos (estado, leyendas): se queda con la primera línea con forma de placa.
            foreach (var linea in lineas)
            {
                if (!Placa.TryCrear(linea.Text, out var encontrada))
                    continue;

                var confianza = linea.Words.Count > 0 ? linea.Words.Average(p => (double)p.Confidence) : 0;
                logger.LogInformation("[Vision] Placa {Placa} ({Confianza:P0})", encontrada.Valor, confianza);
                return (encontrada.Valor, confianza);
            }

            logger.LogInformation("[Vision] Sin placa. Texto leído: {Texto}",
                lineas.Count == 0 ? "(nada)" : string.Join(" | ", lineas.Select(l => l.Text)));
            return (null, 0);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[Vision] Falló la lectura de la placa; queda como no legible.");
            return (null, 0);
        }
    }

    private async Task<TipoVehiculo> LeerTipoAsync(string fotoUrl)
    {
        var o = custom.Value;
        if (!o.Configurado)
            return TipoVehiculo.Desconocido;

        try
        {
            // API de predicción de Custom Vision (el SDK de .NET está obsoleto, se usa por HTTP).
            var url = $"{o.PredictionEndpoint.TrimEnd('/')}/customvision/v3.0/Prediction/{o.ProjectId}" +
                      $"/classify/iterations/{Uri.EscapeDataString(o.PublishedName)}/url";
            using var peticion = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(new { Url = fotoUrl })
            };
            peticion.Headers.Add("Prediction-Key", o.PredictionKey);

            using var respuesta = await http.CreateClient(nameof(LectorPlacasAzure)).SendAsync(peticion);
            respuesta.EnsureSuccessStatusCode();
            var prediccion = await respuesta.Content.ReadFromJsonAsync<PrediccionCustomVision>();

            var mejor = prediccion?.Predictions.MaxBy(p => p.Probability);
            if (mejor is null || mejor.Probability < ProbabilidadMinimaTipo)
                return TipoVehiculo.Desconocido;

            var tipo = TipoDesdeEtiqueta(mejor.TagName);
            logger.LogInformation("[CustomVision] {Etiqueta} → {Tipo} ({Probabilidad:P0})", mejor.TagName, tipo, mejor.Probability);
            return tipo;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[CustomVision] Falló la clasificación; el tipo queda Desconocido.");
            return TipoVehiculo.Desconocido;
        }
    }

    /// <summary>
    /// Las etiquetas del modelo se comparan sin mayúsculas ni acentos ("Camión" = "camion").
    /// Si la etiqueta no es uno de los tipos del sistema, queda Desconocido.
    /// </summary>
    public static TipoVehiculo TipoDesdeEtiqueta(string etiqueta)
    {
        var limpia = new string(etiqueta.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .ToArray());

        return limpia.Trim().ToLowerInvariant() switch
        {
            "carro" or "auto" or "coche" or "car" => TipoVehiculo.Carro,
            "camioneta" or "pickup" or "suv" or "van" => TipoVehiculo.Camioneta,
            "moto" or "motocicleta" or "motorcycle" => TipoVehiculo.Moto,
            "camion" or "truck" or "bus" => TipoVehiculo.Camion,
            _ => TipoVehiculo.Desconocido
        };
    }

    private sealed record PrediccionCustomVision(List<EtiquetaCustomVision> Predictions);

    private sealed record EtiquetaCustomVision(string TagName, double Probability);
}
