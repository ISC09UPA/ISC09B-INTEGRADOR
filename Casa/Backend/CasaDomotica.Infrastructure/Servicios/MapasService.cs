using System.Globalization;
using System.Text.Json;
using CasaDomotica.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CasaDomotica.Infrastructure.Servicios;

/// <summary>Azure Maps: imagen del mapa (con la casa y tú) y tiempo de llegada en coche.</summary>
public sealed class MapasService : IMapas
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly HttpClient _http;
    private readonly MapsOptions _o;
    private readonly ILogger<MapasService> _log;

    public MapasService(HttpClient http, IOptions<MapsOptions> o, ILogger<MapasService> log)
    {
        _http = http;
        _o = o.Value;
        _log = log;
    }

    public bool Configurado =>
        !string.IsNullOrWhiteSpace(_o.Key)
        && !_o.Key.StartsWith("PEGA", StringComparison.OrdinalIgnoreCase)
        && (_o.CasaLat != 0 || _o.CasaLon != 0);

    public async Task<InfoMapa?> CalcularAsync(double lat, double lon, CancellationToken ct = default)
    {
        if (!Configurado)
        {
            return null;
        }

        try
        {
            var url = "https://atlas.microsoft.com/route/directions/json?api-version=1.0"
                      + $"&subscription-key={Uri.EscapeDataString(_o.Key)}"
                      + $"&query={lat.ToString(Inv)},{lon.ToString(Inv)}:{_o.CasaLat.ToString(Inv)},{_o.CasaLon.ToString(Inv)}";

            using var res = await _http.GetAsync(url, ct);
            if (!res.IsSuccessStatusCode)
            {
                _log.LogWarning("Azure Maps (ruta) respondió {Status}", (int)res.StatusCode);
                return null;
            }

            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            var resumen = doc.RootElement.GetProperty("routes")[0].GetProperty("summary");
            var segundos = resumen.GetProperty("travelTimeInSeconds").GetInt32();
            var metros = resumen.GetProperty("lengthInMeters").GetInt32();
            return new InfoMapa((int)Math.Round(segundos / 60.0), Math.Round(metros / 1000.0, 1));
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "No se pudo calcular la ruta con Azure Maps");
            return null;
        }
    }

    public async Task<byte[]?> ImagenAsync(double? lat, double? lon, CancellationToken ct = default)
    {
        if (!Configurado)
        {
            return null;
        }

        try
        {
            const int ancho = 720;
            const int alto = 405;

            var url = "https://atlas.microsoft.com/map/static?api-version=2024-04-01&tilesetId=microsoft.base.darkgrey"
                      + $"&width={ancho}&height={alto}"
                      + $"&subscription-key={Uri.EscapeDataString(_o.Key)}";

            var pinCasa = Uri.EscapeDataString($"default|coC8FF3D||{_o.CasaLon.ToString(Inv)} {_o.CasaLat.ToString(Inv)}");

            if (lat is double la && lon is double lo)
            {
                // Centro entre la casa y el usuario, y un zoom que deja ver los dos puntos.
                var centroLon = (lo + _o.CasaLon) / 2;
                var centroLat = (la + _o.CasaLat) / 2;
                var zoom = CalcularZoom(Math.Abs(lo - _o.CasaLon), Math.Abs(la - _o.CasaLat), ancho, alto);
                var pinYo = Uri.EscapeDataString($"default|coFFFFFF||{lo.ToString(Inv)} {la.ToString(Inv)}");
                url += $"&center={centroLon.ToString(Inv)},{centroLat.ToString(Inv)}&zoom={zoom}&pins={pinCasa}&pins={pinYo}";
            }
            else
            {
                url += $"&center={_o.CasaLon.ToString(Inv)},{_o.CasaLat.ToString(Inv)}&zoom=15&pins={pinCasa}";
            }

            using var res = await _http.GetAsync(url, ct);
            if (!res.IsSuccessStatusCode)
            {
                var cuerpo = await res.Content.ReadAsStringAsync(ct);
                _log.LogWarning("Azure Maps (imagen) respondió {Status}: {Cuerpo}", (int)res.StatusCode, cuerpo);
                return null;
            }

            return await res.Content.ReadAsByteArrayAsync(ct);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "No se pudo pedir el mapa a Azure Maps");
            return null;
        }
    }

    /// <summary>Zoom (0 a 20) para que quepa una diferencia de grados de longitud y latitud en una imagen de ancho x alto.</summary>
    private static int CalcularZoom(double difLon, double difLat, int ancho, int alto)
    {
        // Un margen de 1.6 para que los pines no queden pegados al borde.
        var graus = Math.Max(difLon, difLat * ancho / alto) * 1.6;
        if (graus < 0.0005)
        {
            return 15;
        }

        // En Azure Maps el mundo mide 512 px de ancho en el zoom 0.
        var zoom = (int)Math.Floor(Math.Log2(360.0 * ancho / (512.0 * graus)));
        return Math.Clamp(zoom, 3, 16);
    }
}