using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AlmacenInteligente.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace AlmacenInteligente.Infrastructure.Mapas;

// Ruta y mapa con Azure Maps (cuenta Gen2), por REST con la clave de la cuenta.
// Configuración (User Secrets en local, App Service → Variables de entorno en Azure):
//   Maps:Clave    clave principal de la cuenta de Azure Maps (Autenticación → Clave principal)
// APIs: Route Directions 2025-01-01 (POST, GeoJSON) y Render Get Map Static Image 2024-04-01.
// (Route 1.0 y Render 1.0 están retiradas o por retirarse.)
public class ServicioMapasAzure(string? clave, ILogger<ServicioMapasAzure> log) : IServicioMapas
{
    private const string UrlRuta = "https://atlas.microsoft.com/route/directions?api-version=2025-01-01";
    private const string UrlMapa = "https://atlas.microsoft.com/map/static?api-version=2024-04-01";
    private const int MaximoPuntosTrazo = 80; // la línea va en la URL de la imagen (máximo 100 puntos por path)
    private const int Ancho = 600;
    private const int Alto = 400;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public bool Configurado => !string.IsNullOrWhiteSpace(clave);

    public async Task<RutaCalculada?> CalcularRutaAsync(PuntoMapa origen, PuntoMapa destino, CancellationToken ct = default)
    {
        if (!Configurado) return null;
        try
        {
            // GeoJSON: las coordenadas van como [longitud, latitud].
            var cuerpo = new
            {
                type = "FeatureCollection",
                features = new object[]
                {
                    Punto(origen, 0),
                    Punto(destino, 1)
                },
                travelMode = "driving",
                routeOutputOptions = new[] { "routePath" }
            };

            using var solicitud = new HttpRequestMessage(HttpMethod.Post, UrlRuta)
            {
                Content = new StringContent(JsonSerializer.Serialize(cuerpo), Encoding.UTF8, "application/geo+json")
            };
            solicitud.Headers.Add("subscription-key", clave);
            solicitud.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/geo+json"));

            using var respuesta = await Http.SendAsync(solicitud, ct);
            var texto = await respuesta.Content.ReadAsStringAsync(ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                log.LogError("Azure Maps (ruta) respondió {Codigo}: {Texto}", (int)respuesta.StatusCode, Recortar(texto));
                return null;
            }

            using var json = JsonDocument.Parse(texto);
            foreach (var feature in json.RootElement.GetProperty("features").EnumerateArray())
            {
                if (!feature.TryGetProperty("properties", out var props)) continue;
                if (!props.TryGetProperty("type", out var tipo) || tipo.GetString() != "RoutePath") continue;

                var distancia = props.GetProperty("distanceInMeters").GetDouble();
                var duracion = props.GetProperty("durationInSeconds").GetDouble();

                var trazo = new List<PuntoMapa>();
                if (feature.TryGetProperty("geometry", out var geometria) && geometria.TryGetProperty("coordinates", out var lineas))
                {
                    foreach (var linea in lineas.EnumerateArray())
                        foreach (var par in linea.EnumerateArray())
                            trazo.Add(new PuntoMapa(par[1].GetDouble(), par[0].GetDouble()));
                }

                log.LogInformation("Azure Maps: ruta de {Metros} m y {Segundos} s ({Puntos} puntos).", distancia, duracion, trazo.Count);
                return new RutaCalculada(distancia, duracion, trazo);
            }

            log.LogError("Azure Maps (ruta) no devolvió un RoutePath: {Texto}", Recortar(texto));
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Azure Maps no pudo calcular la ruta.");
            return null;
        }
    }

    public async Task<byte[]?> ObtenerMapaAsync(PuntoMapa origen, PuntoMapa destino, List<PuntoMapa> trazo, CancellationToken ct = default)
    {
        if (!Configurado) return null;
        try
        {
            var puntos = trazo.Count >= 2 ? Simplificar(trazo) : new List<PuntoMapa> { origen, destino };

            // Centro y zoom para que quepan los pines y la ruta en 600x400 (la API no acepta bbox junto con width/height).
            var todos = puntos.Append(origen).Append(destino).ToList();
            double minLat = todos.Min(p => p.Lat), maxLat = todos.Max(p => p.Lat);
            double minLon = todos.Min(p => p.Lon), maxLon = todos.Max(p => p.Lon);
            var centro = $"{N((minLon + maxLon) / 2)},{N((minLat + maxLat) / 2)}";
            var zoom = ZoomQueCabe(minLat, maxLat, minLon, maxLon, Ancho, Alto);

            var trazoTexto = string.Join("|", puntos.Select(p => $"{N(p.Lon)} {N(p.Lat)}"));
            var url = new StringBuilder(UrlMapa)
                .Append("&tilesetId=microsoft.base.road")
                .Append("&width=").Append(Ancho).Append("&height=").Append(Alto)
                .Append("&center=").Append(Uri.EscapeDataString(centro))
                .Append("&zoom=").Append(zoom)
                .Append("&pins=").Append(Uri.EscapeDataString($"default|co1E8E3E||{N(origen.Lon)} {N(origen.Lat)}"))   // proveedor (verde)
                .Append("&pins=").Append(Uri.EscapeDataString($"default|coD32F2F||{N(destino.Lon)} {N(destino.Lat)}")) // almacén (rojo)
                .Append("&path=").Append(Uri.EscapeDataString($"lc0078D4|lw4||{trazoTexto}"))
                .ToString();

            using var solicitud = new HttpRequestMessage(HttpMethod.Get, url);
            solicitud.Headers.Add("subscription-key", clave);

            using var respuesta = await Http.SendAsync(solicitud, ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                log.LogError("Azure Maps (imagen) respondió {Codigo}: {Texto}",
                    (int)respuesta.StatusCode, Recortar(await respuesta.Content.ReadAsStringAsync(ct)));
                return null;
            }

            return await respuesta.Content.ReadAsByteArrayAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Azure Maps no pudo generar la imagen del mapa.");
            return null;
        }
    }

    private static object Punto(PuntoMapa p, int indice) => new
    {
        type = "Feature",
        geometry = new { type = "Point", coordinates = new[] { p.Lon, p.Lat } },
        properties = new { pointIndex = indice, pointType = "waypoint" }
    };

    // Toma puntos a intervalos regulares, siempre con el primero y el último.
    private static List<PuntoMapa> Simplificar(List<PuntoMapa> trazo)
    {
        if (trazo.Count <= MaximoPuntosTrazo) return trazo;
        var paso = (trazo.Count - 1) / (double)(MaximoPuntosTrazo - 1);
        return Enumerable.Range(0, MaximoPuntosTrazo).Select(i => trazo[(int)Math.Round(i * paso)]).ToList();
    }

    // Mayor zoom (Web Mercator, mosaicos de 256 px) en el que el recuadro ocupa como máximo el 80 % de la imagen.
    private static int ZoomQueCabe(double minLat, double maxLat, double minLon, double maxLon, int ancho, int alto)
    {
        static double Y(double lat)
        {
            var rad = lat * Math.PI / 180;
            return Math.Log(Math.Tan(Math.PI / 4 + rad / 2));
        }

        var fraccionLon = Math.Max(maxLon - minLon, 1e-6) / 360.0;
        var fraccionLat = Math.Max(Y(maxLat) - Y(minLat), 1e-6) / (2 * Math.PI);
        var zLon = Math.Log2(ancho * 0.8 / (256 * fraccionLon));
        var zLat = Math.Log2(alto * 0.8 / (256 * fraccionLat));
        return (int)Math.Clamp(Math.Floor(Math.Min(zLon, zLat)), 1, 18);
    }

    private static string N(double valor) => valor.ToString("0.#####", CultureInfo.InvariantCulture);

    private static string Recortar(string texto) => texto.Length <= 500 ? texto : texto[..500];
}
