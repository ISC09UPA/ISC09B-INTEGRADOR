using CiudadInteligente.Application.DTOs;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Web.Seguridad;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CiudadInteligente.Web.Endpoints;

// MICROSERVICIO DE USUARIOS Y DISPOSITIVOS (ciudad-inteligente-usuarios)
public static class UsuariosEndpoints
{
    public static void MapUsuariosEndpoints(this IEndpointRouteBuilder app)
    {
        // ---------------- Auth ----------------
        var auth = app.MapGroup("/Auth").WithTags("Auth");

        // POST /Auth/login  -> { token, expiraEn, usuario }
        auth.MapPost("/login", async (LoginRequestDto request, IAuthService service) =>
        {
            var r = await service.LoginAsync(request);
            return r.Exito
                ? Results.Ok(r.Sesion)
                : Results.Json(new { mensaje = r.Error }, statusCode: StatusCodes.Status401Unauthorized);
        }).RequireRateLimiting("auth");

        // POST /Auth/registro  (crea cuentas de ciudadano)
        auth.MapPost("/registro", async (RegistroDto dto, IAuthService service) =>
        {
            var r = await service.RegistrarAsync(dto);
            return r.Exito
                ? Results.Created("/Auth/yo", r.Sesion)
                : Results.BadRequest(new { mensaje = r.Error });
        }).RequireRateLimiting("auth");

        // GET /Auth/yo
        auth.MapGet("/yo", async (HttpContext ctx, IAuthService service) =>
        {
            var perfil = await service.ObtenerPerfilAsync(ctx.User.UsuarioIdDe());
            return perfil is null ? Results.Unauthorized() : Results.Ok(perfil);
        }).RequireAuthorization();

        // ---------------- Cruce ----------------
        var cruce = app.MapGroup("/Cruce").WithTags("Cruce");

        // GET /Cruce  (estado completo: modo, fase, carriles, dispositivo)
        cruce.MapGet("/", async (ICruceService service) => Results.Ok(await service.ObtenerEstadoAsync()))
            .RequireAuthorization(Claims.PoliticaAdmin);

        // PUT /Cruce/modo  (fijo / adaptativo)
        cruce.MapPut("/modo", async (CambiarModoDto dto, HttpContext ctx, ICruceService service) =>
            Results.Ok(await service.CambiarModoAsync(dto.Adaptativo, ctx.User.UsuarioIdDe())))
            .RequireAuthorization(Claims.PoliticaAdmin);

        // PUT /Cruce/fase  (control manual)
        cruce.MapPut("/fase", async (ForzarFaseDto dto, HttpContext ctx, ICruceService service) =>
            Results.Ok(await service.ForzarFaseAsync(dto.Fase, ctx.User.UsuarioIdDe())))
            .RequireAuthorization(Claims.PoliticaAdmin);

        // POST /Cruce/emergencia  (dar paso a vehículo de emergencia)
        cruce.MapPost("/emergencia", async (EmergenciaDto dto, HttpContext ctx, ICruceService service) =>
            Results.Ok(await service.EmergenciaAsync(dto.Activa, dto.Fase, ctx.User.UsuarioIdDe())))
            .RequireAuthorization(Claims.PoliticaAdmin);

        // GET /Cruce/trafico  (vista del ciudadano)
        cruce.MapGet("/trafico", async (ICruceService service) => Results.Ok(await service.ObtenerTraficoAsync()))
            .RequireAuthorization();

        // ---------------- Dispositivos ----------------
        var disp = app.MapGroup("/Dispositivos").WithTags("Dispositivos");

        // GET /Dispositivos/camara  (última captura de la cámara del cruce + densidad por carril)
        disp.MapGet("/camara", async (IDispositivoService service) => Results.Ok(await service.ObtenerCamaraAsync()))
            .RequireAuthorization(Claims.PoliticaAdmin);

        // GET /Dispositivos/{deviceId}/comandos  (la Raspberry recoge sus comandos si no usa IoT Hub)
        disp.MapGet("/{deviceId}/comandos", async (string deviceId, IDispositivoService service) =>
            await service.EsDispositivoConocidoAsync(deviceId)
                ? Results.Ok(await service.ObtenerComandosPendientesAsync(deviceId))
                : Results.NotFound(new { mensaje = "Dispositivo no registrado" }))
            .RequiereClaveDispositivo();

        // POST /Dispositivos/{deviceId}/comandos/{id}/confirmar   { "exito": true }
        disp.MapPost("/{deviceId}/comandos/{id:int}/confirmar", async (string deviceId, int id, ConfirmacionDto? dto, IDispositivoService service) =>
            await service.ConfirmarComandoAsync(deviceId, id, dto?.Exito ?? true)
                ? Results.NoContent()
                : Results.NotFound(new { mensaje = "Comando no encontrado" }))
            .RequiereClaveDispositivo();

        // POST /Dispositivos/{deviceId}/captura  (form-data, campo "foto": imagen de la cámara del cruce)
        disp.MapPost("/{deviceId}/captura", async (string deviceId, IFormFile foto, IDispositivoService service) =>
        {
            if (!await service.EsDispositivoConocidoAsync(deviceId))
                return Results.NotFound(new { mensaje = "Dispositivo no registrado" });

            var (valida, contentType, error) = await ValidacionImagen.ValidarAsync(foto);
            if (!valida) return Results.BadRequest(new { mensaje = error });

            await using var stream = foto.OpenReadStream();
            var referencia = await service.GuardarCapturaAsync(deviceId, stream, contentType);
            return Results.Ok(new { referencia });
        })
        .RequiereClaveDispositivo()
        .DisableAntiforgery();

        // ---------------- Estadísticas ----------------
        var est = app.MapGroup("/Estadisticas").WithTags("Estadisticas");

        est.MapGet("/flujo", async (IEstadisticasService s) => Results.Ok(await s.ObtenerFlujoAsync()))
            .RequireAuthorization(Claims.PoliticaAdmin);
        est.MapGet("/comparativo", async (IEstadisticasService s) => Results.Ok(await s.ObtenerComparativoAsync()))
            .RequireAuthorization(Claims.PoliticaAdmin);
        est.MapGet("/relacion", async (IEstadisticasService s) => Results.Ok(await s.ObtenerRelacionAsync()))
            .RequireAuthorization(Claims.PoliticaAdmin);
        // la predicción también la ve el ciudadano
        est.MapGet("/prediccion", async (IEstadisticasService s) => Results.Ok(await s.ObtenerPrediccionAsync()))
            .RequireAuthorization();
    }

    public record ConfirmacionDto(bool Exito);
}
