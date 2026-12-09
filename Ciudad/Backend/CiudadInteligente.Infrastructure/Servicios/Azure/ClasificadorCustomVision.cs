using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Infrastructure.Configuracion;
using Microsoft.Extensions.Logging;

namespace CiudadInteligente.Infrastructure.Servicios.Azure;

// AZURE: clasifica la foto con el modelo PROPIO entrenado en Custom Vision (proyecto "Cruce IA",
// detección de objetos con las etiquetas Carro, moto y chocado, fotos de la maqueta).
// Se activa con CUSTOMVISION_ENDPOINT, CUSTOMVISION_KEY y CUSTOMVISION_PROJECT_ID
// (+ CUSTOMVISION_ITERATION = nombre con el que se publicó la iteración, por defecto "cruce-v1").
// Si Custom Vision falla y hay Computer Vision configurado (VISION_KEY), se usa ese de respaldo.
public class ClasificadorCustomVision : IClasificadorImagen
{
    private const string Motor = "Azure Custom Vision (modelo Cruce IA)";

    // etiqueta del modelo -> tipo que se muestra y se guarda (columna TipoVehiculo, máx. 30)
    private static readonly Dictionary<string, string> Tipos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Carro"] = "Automóvil",
        ["moto"] = "Motocicleta",
        ["chocado"] = "Vehículo chocado"
    };

    private readonly IHttpClientFactory _http;
    private readonly ConfiguracionAzure _config;
    private readonly ILogger<ClasificadorCustomVision> _log;
    private readonly ClasificadorAzureVision? _respaldo;

    public ClasificadorCustomVision(IHttpClientFactory http, ConfiguracionAzure config, ILogger<ClasificadorCustomVision> log,
        ClasificadorAzureVision? respaldo = null)
    {
        _http = http;
        _config = config;
        _log = log;
        _respaldo = respaldo;
    }

    public async Task<ResultadoClasificacion> ClasificarAsync(Stream imagen, string contentType, CancellationToken ct = default)
    {
        using var buffer = new MemoryStream();
        await imagen.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();

        try
        {
            var detecciones = await PredecirAsync(bytes, ct);
            return Interpretar(detecciones, _config.CustomVisionUmbral);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _log.LogWarning(ex, "Custom Vision no respondió bien; se usa el respaldo");
            if (_respaldo is not null)
            {
                using var copia = new MemoryStream(bytes);
                return await _respaldo.ClasificarAsync(copia, contentType, ct);
            }
            return new ResultadoClasificacion
            {
                Tipo = "No se pudo clasificar",
                Confianza = 0,
                EsVehiculo = false,
                Etiquetas = new List<string> { "IA no disponible" },
                Motor = Motor
            };
        }
    }

    // Convierte las detecciones del modelo en el resultado que ve la app.
    // Regla: si hay un vehículo chocado con suficiente probabilidad, eso manda (posible accidente);
    // si no, el vehículo más probable. Las etiquetas dicen cuántos de cada uno se ven.
    public static ResultadoClasificacion Interpretar(List<(string Etiqueta, double Probabilidad)> detecciones, double umbral)
    {
        var validas = detecciones
            .Where(d => Tipos.ContainsKey(d.Etiqueta) && d.Probabilidad >= umbral)
            .OrderByDescending(d => d.Probabilidad)
            .ToList();

        if (validas.Count == 0)
        {
            var maximo = detecciones.Count > 0 ? detecciones.Max(d => d.Probabilidad) : 0;
            return new ResultadoClasificacion
            {
                Tipo = "No se detectó un vehículo",
                Confianza = Porcentaje(maximo),
                EsVehiculo = false,
                Etiquetas = new List<string> { $"nada arriba de {Porcentaje(umbral)}%" },
                Motor = Motor
            };
        }

        var chocado = validas.FirstOrDefault(d => d.Etiqueta.Equals("chocado", StringComparison.OrdinalIgnoreCase));
        var mejor = chocado.Etiqueta is not null ? chocado : validas[0];

        var etiquetas = validas
            .GroupBy(d => Tipos[d.Etiqueta])
            .OrderByDescending(g => g.Max(d => d.Probabilidad))
            .Select(g => $"{g.Count()} × {g.Key} ({Porcentaje(g.Max(d => d.Probabilidad))}%)")
            .ToList();
        if (chocado.Etiqueta is not null) etiquetas.Insert(0, "posible accidente");

        return new ResultadoClasificacion
        {
            Tipo = Tipos[mejor.Etiqueta],
            Confianza = Porcentaje(mejor.Probabilidad),
            EsVehiculo = true,
            Etiquetas = etiquetas,
            Motor = Motor
        };
    }

    private static int Porcentaje(double p) => (int)Math.Round(Math.Clamp(p, 0, 1) * 100);

    // POST {endpoint}/customvision/v3.0/Prediction/{proyecto}/detect/iterations/{publicación}/image
    private async Task<List<(string, double)>> PredecirAsync(byte[] imagen, CancellationToken ct)
    {
        var url = string.Format(CultureInfo.InvariantCulture,
            "{0}/customvision/v3.0/Prediction/{1}/detect/iterations/{2}/image",
            _config.CustomVisionEndpoint!.TrimEnd('/'), _config.CustomVisionProjectId,
            Uri.EscapeDataString(_config.CustomVisionIteracion));

        var cliente = _http.CreateClient("vision");
        using var contenido = new ByteArrayContent(imagen);
        contenido.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, url) { Content = contenido };
        peticion.Headers.Add("Prediction-Key", _config.CustomVisionKey);

        using var respuesta = await cliente.SendAsync(peticion, ct);
        var texto = await respuesta.Content.ReadAsStringAsync(ct);
        if (!respuesta.IsSuccessStatusCode)
        {
            _log.LogWarning("Custom Vision respondió {Codigo}: {Cuerpo}", (int)respuesta.StatusCode, texto.Length > 300 ? texto[..300] : texto);
            throw new HttpRequestException($"Custom Vision respondió {(int)respuesta.StatusCode}", null, respuesta.StatusCode);
        }

        using var json = JsonDocument.Parse(texto);
        var lista = new List<(string, double)>();
        if (json.RootElement.TryGetProperty("predictions", out var predicciones))
            foreach (var p in predicciones.EnumerateArray())
                lista.Add((p.GetProperty("tagName").GetString() ?? "", p.GetProperty("probability").GetDouble()));
        return lista;
    }
}
