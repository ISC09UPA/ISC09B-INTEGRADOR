using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using AlimentadorInteligente.Application.Abstractions;
using AlimentadorInteligente.Application.DTOs;
using AlimentadorInteligente.Application.Exceptions;
using AlimentadorInteligente.Infrastructure.Options;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AlimentadorInteligente.Infrastructure.Mapas;

/// <summary>
/// Tiendas de abarrotes cerca de un punto con Azure Maps. Usa la Search API v1 porque la versión
/// 2026-01-01 ya no tiene búsqueda de POIs por categoría; está detrás de <see cref="IBuscadorTiendas"/>
/// para poder cambiar de API sin tocar la aplicación.
/// </summary>
public class AzureMapsService(
    HttpClient http, IOptions<AzureMapsOptions> opciones, IMemoryCache cache, ILogger<AzureMapsService> logger)
    : IBuscadorTiendas, ICredencialMapa
{
    private const string ClaveCategorias = "maps:categorias";
    private const string MensajeSinTiendas = "No se pudieron consultar las tiendas";
    private const string MensajeSinAutenticacion = "No se pudo autenticar con Azure Maps";
    private const string MensajeSinConfiguracion = "Azure Maps no está configurado.";
    private const int LimiteResultados = 100;
    private const int MaxTiendas = 60;

    private static readonly TokenRequestContext Alcance = new(["https://atlas.microsoft.com/.default"]);
    private static readonly TimeSpan VigenciaCategorias = TimeSpan.FromHours(24);
    private static readonly TimeSpan VigenciaTiendas = TimeSpan.FromMinutes(10);
    /// <summary>Una sola credencial para todo el proceso: la resolución de identidad tarda y se reutiliza.</summary>
    private static readonly DefaultAzureCredential Credencial = new();

    private string Base => opciones.Value.BaseUrl.TrimEnd('/');

    public async Task<IReadOnlyList<TiendaDto>> BuscarAsync(double lat, double lon, int radioMetros, CancellationToken ct = default)
    {
        // Redondear a 3 decimales (~100 m) agrupa las búsquedas de la misma zona en una sola consulta
        var clave = string.Create(CultureInfo.InvariantCulture, $"maps:tiendas:{lat:F3}:{lon:F3}:{radioMetros}");
        if (cache.TryGetValue(clave, out IReadOnlyList<TiendaDto>? guardadas) && guardadas is not null)
            return guardadas;

        var categorias = await ObtenerCategoriasAsync(ct);
        var url = $"{Base}/search/nearby/json?api-version=1.0"
                  + $"&lat={Invariante(lat)}&lon={Invariante(lon)}&radius={radioMetros.ToString(CultureInfo.InvariantCulture)}"
                  + $"&limit={LimiteResultados}&language=es-419&categorySet={string.Join(',', categorias.Keys.Order())}";

        var tiendas = LeerTiendas(await EnviarAsync(url, ct), categorias);
        cache.Set(clave, (IReadOnlyList<TiendaDto>)tiendas, VigenciaTiendas);
        return tiendas;
    }

    public async Task<CredencialMapaDto> ObtenerAsync(CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(opciones.Value.SubscriptionKey))
            return new CredencialMapaDto("clave", opciones.Value.SubscriptionKey, null, null);
        if (string.IsNullOrWhiteSpace(opciones.Value.ClientId))
            throw new ServicioNoDisponibleException(MensajeSinConfiguracion);

        var token = await ObtenerTokenAsync(ct);
        return new CredencialMapaDto("aad", token.Token, opciones.Value.ClientId, token.ExpiresOn);
    }

    /// <summary>IDs de categoría de Azure Maps que se consideran tienda, según el árbol de categorías.</summary>
    private async Task<IReadOnlyDictionary<int, CategoriaTienda>> ObtenerCategoriasAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(ClaveCategorias, out IReadOnlyDictionary<int, CategoriaTienda>? guardadas) && guardadas is not null)
            return guardadas;

        var raiz = await EnviarAsync($"{Base}/search/poi/category/tree/json?api-version=1.0&language=en-US", ct);
        var categorias = new Dictionary<int, CategoriaTienda>();
        if (raiz.TryGetProperty("categories", out var arbol))
            foreach (var nodo in arbol.EnumerateArray())
                RecorrerCategorias(nodo, categorias);

        if (categorias.Count == 0)
        {
            // No se cachea un árbol vacío: la siguiente búsqueda vuelve a intentarlo
            logger.LogWarning("Azure Maps no devolvió categorías de tiendas");
            return categorias;
        }

        cache.Set(ClaveCategorias, (IReadOnlyDictionary<int, CategoriaTienda>)categorias, VigenciaCategorias);
        return categorias;
    }

    private static void RecorrerCategorias(JsonElement nodo, Dictionary<int, CategoriaTienda> categorias)
    {
        var textos = new List<string?> { Texto(nodo, "name") };
        if (nodo.TryGetProperty("synonyms", out var sinonimos))
            textos.AddRange(sinonimos.EnumerateArray().Select(s => s.GetString()));

        if (Entero(nodo, "id") is { } id && Clasificar(textos) is { } categoria)
            categorias[id] = categoria;

        if (nodo.TryGetProperty("children", out var hijos))
            foreach (var hijo in hijos.EnumerateArray())
                RecorrerCategorias(hijo, categorias);
    }

    /// <summary>Super tiene prioridad sobre Mini y Abarrotes cuando un nombre calza con varias palabras.</summary>
    private static CategoriaTienda? Clasificar(IEnumerable<string?> textos)
    {
        var nombres = textos.OfType<string>().Select(t => t.ToLowerInvariant()).ToList();
        bool Contiene(string clave) => nombres.Any(n => n.Contains(clave, StringComparison.Ordinal));

        if (Contiene("supermarket") || Contiene("hypermarket")) return CategoriaTienda.Super;
        if (Contiene("convenience")) return CategoriaTienda.Mini;
        // "market" solo como nombre exacto: como subcadena también atrapa "flea market", "stock market", etc.
        if (Contiene("grocery") || Contiene("food market") || nombres.Contains("market")) return CategoriaTienda.Abarrotes;
        return null;
    }

    private static List<TiendaDto> LeerTiendas(JsonElement raiz, IReadOnlyDictionary<int, CategoriaTienda> categorias)
    {
        if (!raiz.TryGetProperty("results", out var resultados)) return [];

        var tiendas = new List<TiendaDto>();
        var vistos = new HashSet<string>();
        foreach (var resultado in resultados.EnumerateArray())
        {
            if (!resultado.TryGetProperty("poi", out var poi)) continue;
            var nombre = Texto(poi, "name");
            var id = Texto(resultado, "id");
            if (string.IsNullOrWhiteSpace(nombre) || string.IsNullOrWhiteSpace(id) || !vistos.Add(id)) continue;
            if (CategoriaDe(poi, categorias) is not { } categoria) continue;
            if (!resultado.TryGetProperty("position", out var posicion)) continue;
            if (Numero(posicion, "lat") is not { } lat || Numero(posicion, "lon") is not { } lon) continue;

            var direccion = resultado.TryGetProperty("address", out var domicilio)
                ? Texto(domicilio, "freeformAddress")
                : null;
            tiendas.Add(new TiendaDto(
                id, nombre.Trim(), categoria, lat, lon, direccion, Texto(poi, "phone"),
                (int)Math.Round(Numero(resultado, "dist") ?? 0)));
        }

        return tiendas.OrderBy(t => t.DistanciaMetros).Take(MaxTiendas).ToList();
    }

    private static CategoriaTienda? CategoriaDe(JsonElement poi, IReadOnlyDictionary<int, CategoriaTienda> categorias)
    {
        if (poi.TryGetProperty("categorySet", out var conjunto))
            foreach (var categoria in conjunto.EnumerateArray())
                if (Entero(categoria, "id") is { } id && categorias.TryGetValue(id, out var encontrada))
                    return encontrada;

        // Por si el resultado no trae el ID esperado: se mira el nombre de las categorías del POI
        if (poi.TryGetProperty("categories", out var nombres))
            return Clasificar(nombres.EnumerateArray().Select(n => n.GetString()));
        return null;
    }

    private async Task<JsonElement> EnviarAsync(string url, CancellationToken ct)
    {
        using var solicitud = new HttpRequestMessage(HttpMethod.Get, url);
        await AutorizarAsync(solicitud, ct);

        try
        {
            using var respuesta = await http.SendAsync(solicitud, ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                logger.LogWarning("Azure Maps respondió {Status} en {Ruta}", respuesta.StatusCode, solicitud.RequestUri?.AbsolutePath);
                throw new ServicioNoDisponibleException(MensajeSinTiendas);
            }

            await using var flujo = await respuesta.Content.ReadAsStreamAsync(ct);
            using var documento = await JsonDocument.ParseAsync(flujo, cancellationToken: ct);
            return documento.RootElement.Clone();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException
                                   || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "No se pudo consultar Azure Maps");
            throw new ServicioNoDisponibleException(MensajeSinTiendas);
        }
    }

    /// <summary>Llave de suscripción (desarrollo) → token de Entra ID con client id → sin configuración.</summary>
    private async Task AutorizarAsync(HttpRequestMessage solicitud, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(opciones.Value.SubscriptionKey))
        {
            solicitud.Headers.TryAddWithoutValidation("subscription-key", opciones.Value.SubscriptionKey);
            return;
        }

        if (string.IsNullOrWhiteSpace(opciones.Value.ClientId))
            throw new ServicioNoDisponibleException(MensajeSinConfiguracion);

        var token = await ObtenerTokenAsync(ct);
        solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        solicitud.Headers.TryAddWithoutValidation("x-ms-client-id", opciones.Value.ClientId);
    }

    private async Task<AccessToken> ObtenerTokenAsync(CancellationToken ct)
    {
        try
        {
            return await Credencial.GetTokenAsync(Alcance, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "No se pudo obtener el token de Azure Maps");
            throw new ServicioNoDisponibleException(MensajeSinAutenticacion);
        }
    }

    private static string Invariante(double valor) => valor.ToString("0.#####", CultureInfo.InvariantCulture);

    private static string? Texto(JsonElement elemento, string propiedad)
        => elemento.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.String
            ? valor.GetString()
            : null;

    private static int? Entero(JsonElement elemento, string propiedad)
    {
        if (!elemento.TryGetProperty(propiedad, out var valor)) return null;
        if (valor.ValueKind == JsonValueKind.Number && valor.TryGetInt32(out var numero)) return numero;
        return valor.ValueKind == JsonValueKind.String && int.TryParse(valor.GetString(), out var texto) ? texto : null;
    }

    private static double? Numero(JsonElement elemento, string propiedad)
        => elemento.TryGetProperty(propiedad, out var valor) && valor.TryGetDouble(out var numero) ? numero : null;
}
