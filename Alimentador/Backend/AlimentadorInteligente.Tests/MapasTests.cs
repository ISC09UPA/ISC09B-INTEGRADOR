using System.Net;
using System.Text;
using AlimentadorInteligente.API.Controllers;
using AlimentadorInteligente.Application.Abstractions;
using AlimentadorInteligente.Application.DTOs;
using AlimentadorInteligente.Application.Exceptions;
using AlimentadorInteligente.Infrastructure.Mapas;
using AlimentadorInteligente.Infrastructure.Options;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AlimentadorInteligente.Tests;

public class MapasTests
{
    private const string ArbolCategorias = """
        {"categories":[{"id":1,"name":"Shopping","synonyms":["stores"],"children":[
          {"id":9376,"name":"Supermarkets","synonyms":["hypermarket"]},
          {"id":9545,"name":"Convenience Stores","synonyms":["mini market"]},
          {"id":9430,"name":"Grocery Stores","synonyms":["food market"]},
          {"id":9999,"name":"Flea Markets","synonyms":["swap meet"]}]}]}
        """;

    private const string TiendasCercanas = """
        {"results":[
          {"type":"POI","id":"super","dist":820.4,"poi":{"name":"Supermercado Soriana","phone":"+52 33 1234 5678",
            "categorySet":[{"id":9376}]},"address":{"freeformAddress":"Av. Vallarta 123"},
            "position":{"lat":21.881,"lon":-102.291}},
          {"type":"POI","id":"abarrotes","dist":310.9,"poi":{"name":"Abarrotes Doña Mari","categorySet":[{"id":9430}]},
            "address":{"freeformAddress":"Calle Hidalgo 5"},"position":{"lat":21.882,"lon":-102.292}},
          {"type":"POI","id":"mini","dist":515.0,"poi":{"name":"Oxxo","categorySet":[{"id":9545}]},
            "position":{"lat":21.883,"lon":-102.293}},
          {"type":"POI","id":"super","dist":900.0,"poi":{"name":"Supermercado Soriana","categorySet":[{"id":9376}]},
            "position":{"lat":21.881,"lon":-102.291}},
          {"type":"POI","id":"sin-nombre","dist":100.0,"poi":{"categorySet":[{"id":9376}]},
            "position":{"lat":21.884,"lon":-102.294}}
        ]}
        """;

    private const string Llave = "llave-de-prueba";

    [Fact]
    public async Task Clasifica_las_tiendas_y_las_ordena_por_distancia()
    {
        var handler = new HandlerMapas();
        var servicio = Servicio(handler);

        var tiendas = await servicio.BuscarAsync(21.88, -102.29, 3000);

        Assert.Equal(new[] { "Abarrotes", "Mini", "Super" }, tiendas.Select(t => t.Categoria.ToString()));
        Assert.Equal(new[] { 311, 515, 820 }, tiendas.Select(t => t.DistanciaMetros));
        Assert.Equal("Abarrotes Doña Mari", tiendas[0].Nombre);
        Assert.Equal("Calle Hidalgo 5", tiendas[0].Direccion);
        Assert.Null(tiendas[0].Telefono);
        Assert.Equal("+52 33 1234 5678", tiendas[2].Telefono);

        // El árbol se consulta una vez y las categorías se piden todas juntas, con la llave en el header
        var busqueda = Assert.Single(handler.Solicitudes, s => s.Url.Contains("/search/nearby/json"));
        Assert.Contains("categorySet=9376,9430,9545", busqueda.Url);
        Assert.DoesNotContain("9999", busqueda.Url);   // "Flea Markets" no es una tienda de alimento
        Assert.Contains("lat=21.88&lon=-102.29", busqueda.Url);
        Assert.Equal(Llave, busqueda.Llave);
        Assert.Single(handler.Solicitudes, s => s.Url.Contains("/search/poi/category/tree/json"));
    }

    [Fact]
    public async Task Sin_configuracion_el_servicio_no_esta_disponible()
    {
        var servicio = Servicio(new HandlerMapas(), new AzureMapsOptions());

        await Assert.ThrowsAsync<ServicioNoDisponibleException>(() => servicio.BuscarAsync(21.88, -102.29, 3000));
        await Assert.ThrowsAsync<ServicioNoDisponibleException>(() => servicio.ObtenerAsync());
    }

    [Fact]
    public async Task Si_azure_maps_falla_se_responde_servicio_no_disponible()
    {
        var servicio = Servicio(new HandlerMapas { Estado = HttpStatusCode.InternalServerError });

        await Assert.ThrowsAsync<ServicioNoDisponibleException>(() => servicio.BuscarAsync(21.88, -102.29, 3000));
    }

    [Fact]
    public async Task Con_llave_la_credencial_es_de_tipo_clave()
        => Assert.Equal(
            new CredencialMapaDto("clave", Llave, null, null),
            await Servicio(new HandlerMapas()).ObtenerAsync());

    [Fact]
    public async Task El_controlador_valida_las_coordenadas_y_el_radio()
    {
        var controlador = new TiendasController(new BuscadorFalso(), new CredencialFalsa());

        var latitud = Assert.IsType<BadRequestObjectResult>((await controlador.Cercanas(91, 0)).Result);
        var errores = Assert.IsType<ValidationProblemDetails>(latitud.Value);
        Assert.True(errores.Errors.ContainsKey("lat"));

        var longitud = Assert.IsType<BadRequestObjectResult>((await controlador.Cercanas(21.88, -200)).Result);
        Assert.True(Assert.IsType<ValidationProblemDetails>(longitud.Value).Errors.ContainsKey("lon"));

        var radio = Assert.IsType<BadRequestObjectResult>((await controlador.Cercanas(21.88, -102.29, 200)).Result);
        Assert.True(Assert.IsType<ValidationProblemDetails>(radio.Value).Errors.ContainsKey("radio"));

        Assert.IsType<OkObjectResult>((await controlador.Cercanas(21.88, -102.29, 3000)).Result);
    }

    private static AzureMapsService Servicio(
        HttpMessageHandler handler, AzureMapsOptions? opciones = null, IMemoryCache? cache = null)
        => new(
            new HttpClient(handler),
            Options.Create(opciones ?? new AzureMapsOptions { SubscriptionKey = Llave }),
            cache ?? new MemoryCache(new MemoryCacheOptions()),
            NullLogger<AzureMapsService>.Instance);

    private sealed class HandlerMapas : HttpMessageHandler
    {
        public HttpStatusCode Estado { get; init; } = HttpStatusCode.OK;

        public List<(string Url, string? Llave)> Solicitudes { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken ct)
        {
            var url = solicitud.RequestUri!.ToString();
            Solicitudes.Add((url, solicitud.Headers.TryGetValues("subscription-key", out var llave) ? llave.First() : null));

            var json = url.Contains("category/tree") ? ArbolCategorias : TiendasCercanas;
            return Task.FromResult(new HttpResponseMessage(Estado)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class BuscadorFalso : IBuscadorTiendas
    {
        public Task<IReadOnlyList<TiendaDto>> BuscarAsync(double lat, double lon, int radioMetros, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<TiendaDto>>(
                [new TiendaDto("oxxo", "Oxxo", CategoriaTienda.Mini, lat, lon, null, null, 400)]);
    }

    private sealed class CredencialFalsa : ICredencialMapa
    {
        public Task<CredencialMapaDto> ObtenerAsync(CancellationToken ct = default)
            => Task.FromResult(new CredencialMapaDto("clave", Llave, null, null));
    }
}
