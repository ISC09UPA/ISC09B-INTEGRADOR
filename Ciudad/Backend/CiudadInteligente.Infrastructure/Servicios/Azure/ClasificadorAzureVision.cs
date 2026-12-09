using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Infrastructure.Configuracion;
using Microsoft.Extensions.Logging;

namespace CiudadInteligente.Infrastructure.Servicios.Azure;

// AZURE: clasifica el vehículo con Computer Vision (recurso ciudad-inteligente-vision).
// Usa Image Analysis 4.0 (funciones "tags" y "objects"); si la región no lo soporta, usa la API 3.2.
// Se activa con VISION_KEY y VISION_ENDPOINT (Claves y punto de conexión del recurso).
public class ClasificadorAzureVision : IClasificadorImagen
{
    private const string Motor = "Azure Computer Vision";

    // etiqueta en inglés que regresa Azure -> (tipo para mostrar, es específica)
    private static readonly Dictionary<string, (string Tipo, bool Especifica)> Mapa = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bus"] = ("Autobús", true), ["school bus"] = ("Autobús", true), ["minibus"] = ("Autobús", true),
        ["truck"] = ("Camión", true), ["dump truck"] = ("Camión", true), ["trailer truck"] = ("Camión", true),
        ["semi"] = ("Camión", true), ["fire truck"] = ("Camión", true), ["tow truck"] = ("Camión", true),
        ["garbage truck"] = ("Camión", true), ["lorry"] = ("Camión", true),
        ["pickup truck"] = ("Camioneta", true), ["van"] = ("Camioneta", true), ["minivan"] = ("Camioneta", true),
        ["suv"] = ("Camioneta", true), ["sport utility vehicle"] = ("Camioneta", true), ["jeep"] = ("Camioneta", true),
        ["motorcycle"] = ("Motocicleta", true), ["motorbike"] = ("Motocicleta", true), ["scooter"] = ("Motocicleta", true),
        ["moped"] = ("Motocicleta", true),
        ["bicycle"] = ("Bicicleta", true), ["bike"] = ("Bicicleta", true),
        ["taxi"] = ("Automóvil", true), ["sedan"] = ("Automóvil", true), ["sports car"] = ("Automóvil", true),
        ["hatchback"] = ("Automóvil", true), ["coupe"] = ("Automóvil", true), ["station wagon"] = ("Automóvil", true),
        ["car"] = ("Automóvil", false), ["vehicle"] = ("Automóvil", false), ["land vehicle"] = ("Automóvil", false),
        ["automobile"] = ("Automóvil", false), ["motor vehicle"] = ("Automóvil", false)
    };

    private readonly IHttpClientFactory _http;
    private readonly ConfiguracionAzure _config;
    private readonly ILogger<ClasificadorAzureVision> _log;

    public ClasificadorAzureVision(IHttpClientFactory http, ConfiguracionAzure config, ILogger<ClasificadorAzureVision> log)
    {
        _http = http;
        _config = config;
        _log = log;
    }

    public async Task<ResultadoClasificacion> ClasificarAsync(Stream imagen, string contentType, CancellationToken ct = default)
    {
        using var buffer = new MemoryStream();
        await imagen.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();

        List<(string Nombre, double Confianza)> candidatos;
        if (_config.VisionApi == "3.2")
        {
            candidatos = await AnalizarV32Async(bytes, ct);
        }
        else
        {
            try
            {
                candidatos = await AnalizarV40Async(bytes, ct);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
            {
                _log.LogWarning("Image Analysis 4.0 no disponible ({Codigo}); se usa la API 3.2", ex.StatusCode);
                candidatos = await AnalizarV32Async(bytes, ct);
            }
        }

        return Interpretar(candidatos);
    }

    public static ResultadoClasificacion Interpretar(List<(string Nombre, double Confianza)> candidatos)
    {
        var etiquetas = candidatos.OrderByDescending(c => c.Confianza)
            .Select(c => c.Nombre).Distinct(StringComparer.OrdinalIgnoreCase).Take(6).ToList();

        var vehiculos = candidatos
            .Where(c => Mapa.ContainsKey(c.Nombre))
            .Select(c => (Info: Mapa[c.Nombre], c.Confianza))
            .ToList();

        if (vehiculos.Count == 0)
        {
            return new ResultadoClasificacion
            {
                Tipo = "No se detectó un vehículo",
                Confianza = (int)Math.Round((candidatos.Count > 0 ? candidatos.Max(c => c.Confianza) : 0) * 100),
                EsVehiculo = false,
                Etiquetas = etiquetas,
                Motor = Motor
            };
        }

        // Preferimos una etiqueta específica (moto, camión...) sobre una genérica ("vehicle")
        var especificas = vehiculos.Where(v => v.Info.Especifica).ToList();
        var mejor = (especificas.Count > 0 ? especificas : vehiculos).OrderByDescending(v => v.Confianza).First();
        var confianza = Math.Max(mejor.Confianza, vehiculos.Max(v => v.Confianza));

        return new ResultadoClasificacion
        {
            Tipo = mejor.Info.Tipo,
            Confianza = (int)Math.Round(Math.Clamp(confianza, 0, 1) * 100),
            EsVehiculo = true,
            Etiquetas = etiquetas,
            Motor = Motor
        };
    }

    // POST {endpoint}/computervision/imageanalysis:analyze?api-version=2024-02-01&features=tags,objects
    private async Task<List<(string, double)>> AnalizarV40Async(byte[] imagen, CancellationToken ct)
    {
        var url = $"{_config.VisionEndpoint!.TrimEnd('/')}/computervision/imageanalysis:analyze?api-version=2024-02-01&features=tags,objects";
        using var json = await LlamarAsync(url, imagen, ct);
        var lista = new List<(string, double)>();
        var raiz = json.RootElement;

        if (raiz.TryGetProperty("objectsResult", out var objetos) && objetos.TryGetProperty("values", out var valores))
            foreach (var o in valores.EnumerateArray())
                if (o.TryGetProperty("tags", out var tags))
                    foreach (var t in tags.EnumerateArray())
                        lista.Add((t.GetProperty("name").GetString() ?? "", t.GetProperty("confidence").GetDouble()));

        if (raiz.TryGetProperty("tagsResult", out var tagsResult) && tagsResult.TryGetProperty("values", out var tagValores))
            foreach (var t in tagValores.EnumerateArray())
                lista.Add((t.GetProperty("name").GetString() ?? "", t.GetProperty("confidence").GetDouble()));

        return lista;
    }

    // POST {endpoint}/vision/v3.2/analyze?visualFeatures=Objects,Tags
    private async Task<List<(string, double)>> AnalizarV32Async(byte[] imagen, CancellationToken ct)
    {
        var url = $"{_config.VisionEndpoint!.TrimEnd('/')}/vision/v3.2/analyze?visualFeatures=Objects,Tags";
        using var json = await LlamarAsync(url, imagen, ct);
        var lista = new List<(string, double)>();
        var raiz = json.RootElement;

        if (raiz.TryGetProperty("objects", out var objetos))
            foreach (var o in objetos.EnumerateArray())
            {
                // cada objeto puede traer un "padre" (ej. car -> Land vehicle -> Vehicle)
                var actual = o;
                var nombreProp = "object";
                while (true)
                {
                    if (actual.TryGetProperty(nombreProp, out var nombre) && actual.TryGetProperty("confidence", out var conf))
                        lista.Add((nombre.GetString() ?? "", conf.GetDouble()));
                    if (!actual.TryGetProperty("parent", out var padre)) break;
                    actual = padre;
                }
            }

        if (raiz.TryGetProperty("tags", out var tags))
            foreach (var t in tags.EnumerateArray())
                lista.Add((t.GetProperty("name").GetString() ?? "", t.GetProperty("confidence").GetDouble()));

        return lista;
    }

    private async Task<JsonDocument> LlamarAsync(string url, byte[] imagen, CancellationToken ct)
    {
        var cliente = _http.CreateClient("vision");
        using var contenido = new ByteArrayContent(imagen);
        contenido.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, url) { Content = contenido };
        peticion.Headers.Add("Ocp-Apim-Subscription-Key", _config.VisionKey);

        using var respuesta = await cliente.SendAsync(peticion, ct);
        var texto = await respuesta.Content.ReadAsStringAsync(ct);
        if (!respuesta.IsSuccessStatusCode)
        {
            _log.LogWarning("Computer Vision respondió {Codigo}: {Cuerpo}", (int)respuesta.StatusCode, texto.Length > 300 ? texto[..300] : texto);
            throw new HttpRequestException($"Computer Vision respondió {(int)respuesta.StatusCode}", null, respuesta.StatusCode);
        }
        return JsonDocument.Parse(texto);
    }
}
