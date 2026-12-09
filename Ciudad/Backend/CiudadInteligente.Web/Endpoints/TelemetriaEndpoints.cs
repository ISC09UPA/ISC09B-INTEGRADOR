using System.Text;
using System.Text.Json;
using CiudadInteligente.Application.DTOs;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Web.Seguridad;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CiudadInteligente.Web.Endpoints;

// Entrada HTTP de telemetría (respaldo de IoT Hub y modo local).
// NUNCA procesa directo: encola en "telemetria" (Service Bus o cola en memoria), igual que IoT Hub.
public static class TelemetriaEndpoints
{
    private const int TamanoMaximo = 256 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void MapTelemetriaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/Telemetria").WithTags("Telemetria");

        // POST /Telemetria/eventos   (mismo JSON que se manda a IoT Hub; ver Docs/CONTRATO_TELEMETRIA.md)
        group.MapPost("/eventos", async (HttpRequest request, IColaTelemetria cola) =>
        {
            if (request.ContentLength > TamanoMaximo) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

            using var lector = new StreamReader(request.Body, Encoding.UTF8);
            var cuerpo = await lector.ReadToEndAsync();
            if (cuerpo.Length > TamanoMaximo) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

            try
            {
                using var doc = JsonDocument.Parse(cuerpo);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    return Results.BadRequest(new { mensaje = "Se esperaba un objeto JSON" });
            }
            catch (JsonException)
            {
                return Results.BadRequest(new { mensaje = "JSON inválido" });
            }

            await cola.EncolarAsync(cuerpo);
            return Results.Accepted(value: new { encolado = true });
        })
        .RequiereClaveDispositivo();

        // POST /Telemetria/lecturas   (formato anterior: { carriles: [ { carril, vehiculosEnCola, ... } ] })
        group.MapPost("/lecturas", async (LecturasCruceDto dto, IColaTelemetria cola) =>
        {
            if (dto.Carriles.Count == 0) return Results.BadRequest(new { mensaje = "Sin carriles" });
            await cola.EncolarAsync(JsonSerializer.Serialize(dto, Json));
            return Results.Accepted(value: new { registradas = dto.Carriles.Count, encolado = true });
        })
        .RequiereClaveDispositivo();

        // POST /Cruce/peatonal  (compatibilidad: botón peatonal por HTTP)
        app.MapPost("/Cruce/peatonal", async (IColaTelemetria cola) =>
        {
            await cola.EncolarAsync("{\"tipo\":\"boton_peatonal\"}");
            return Results.Accepted();
        })
        .WithTags("Telemetria")
        .RequiereClaveDispositivo();
    }
}
