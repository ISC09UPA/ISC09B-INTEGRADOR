using CiudadInteligente.Application.DTOs;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Domain.Enums;
using CiudadInteligente.Web.Seguridad;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CiudadInteligente.Web.Endpoints;

// MICROSERVICIO DE ALERTAS E INCIDENTES (ciudad-inteligente-alertas)
public static class AlertasEndpoints
{
    public static void MapAlertasEndpoints(this IEndpointRouteBuilder app)
    {
        // ---------------- Alertas ----------------
        var alertas = app.MapGroup("/Alertas").WithTags("Alertas").RequireAuthorization(Claims.PoliticaAdmin);

        // GET /Alertas?pendientes=true&limite=30
        alertas.MapGet("/", async (bool? pendientes, int? limite, IAlertaService service) =>
            Results.Ok(await service.ObtenerAsync(pendientes ?? false, limite ?? 30)));

        // GET /Alertas/resumen  -> { pendientes, ultimaId, ultima }  (la app lo consulta para el globito y avisos)
        alertas.MapGet("/resumen", async (IAlertaService service) => Results.Ok(await service.ObtenerResumenAsync()));

        // PUT /Alertas/{id}/atender
        alertas.MapPut("/{id:int}/atender", async (int id, IAlertaService service) =>
            await service.AtenderAsync(id) ? Results.NoContent() : Results.NotFound(new { mensaje = "Alerta no encontrada" }));

        // PUT /Alertas/atender-todas
        alertas.MapPut("/atender-todas", async (IAlertaService service) =>
            Results.Ok(new { atendidas = await service.AtenderTodasAsync() }));

        // ---------------- Notificaciones push ----------------
        var notif = app.MapGroup("/Notificaciones").WithTags("Notificaciones").RequireAuthorization();

        // POST /Notificaciones/registro  { token, tipoToken: fcm|apns|expo, plataforma }
        notif.MapPost("/registro", async (RegistroNotificacionDto dto, HttpContext ctx, IAlertaService service) =>
        {
            await service.RegistrarDispositivoAsync(ctx.User.UsuarioIdDe(), ctx.User.RolDe(), dto);
            return Results.NoContent();
        });

        // POST /Notificaciones/baja  { token }   (al cerrar sesión)
        notif.MapPost("/baja", async (RegistroNotificacionDto dto, HttpContext ctx, IAlertaService service) =>
        {
            await service.EliminarDispositivoAsync(ctx.User.UsuarioIdDe(), dto.Token);
            return Results.NoContent();
        });

        // ---------------- Reportes ciudadanos (Incidentes) ----------------
        var reportes = app.MapGroup("/Reportes").WithTags("Reportes").RequireAuthorization();

        // GET /Reportes?estado=Abierto   (administrador)
        reportes.MapGet("/", async (EstadoIncidente? estado, IReporteService service) =>
            Results.Ok(await service.ObtenerTodosAsync(estado)))
            .RequireAuthorization(Claims.PoliticaAdmin);

        // GET /Reportes/mios   (historial del ciudadano)
        reportes.MapGet("/mios", async (HttpContext ctx, IReporteService service) =>
            Results.Ok(await service.ObtenerMiosAsync(ctx.User.UsuarioIdDe())));

        // GET /Reportes/{id}   (admin o el autor)
        reportes.MapGet("/{id:int}", async (int id, HttpContext ctx, IReporteService service) =>
        {
            var r = await service.ObtenerAsync(id, ctx.User.UsuarioIdDe(), ctx.User.EsAdmin());
            return r is null ? Results.NotFound(new { mensaje = "Reporte no encontrado" }) : Results.Ok(r);
        });

        // POST /Reportes   (el usuario se toma del token)
        reportes.MapPost("/", async (CrearReporteDto dto, HttpContext ctx, IReporteService service) =>
        {
            var creado = await service.CrearAsync(dto, ctx.User.UsuarioIdDe());
            return Results.Created($"/Reportes/{creado.Id}", creado);
        });

        // PUT /Reportes/{id}/estado   { "estado": "Atendido" | "EnRevision" | "Descartado" | "Abierto" }
        reportes.MapPut("/{id:int}/estado", async (int id, CambiarEstadoReporteDto dto, IReporteService service) =>
            await service.CambiarEstadoAsync(id, dto.Estado) ? Results.NoContent() : Results.NotFound(new { mensaje = "Reporte no encontrado" }))
            .RequireAuthorization(Claims.PoliticaAdmin);

        // PUT /Reportes/{id}/atender   (compatibilidad)
        reportes.MapPut("/{id:int}/atender", async (int id, IReporteService service) =>
            await service.CambiarEstadoAsync(id, EstadoIncidente.Atendido) ? Results.NoContent() : Results.NotFound(new { mensaje = "Reporte no encontrado" }))
            .RequireAuthorization(Claims.PoliticaAdmin);

        // POST /Reportes/clasificar   (form-data, campo "foto") -> { tipo, confianza, esVehiculo, fotoUrl, fotoVistaUrl }
        reportes.MapPost("/clasificar", async (IFormFile foto, IReporteService service) =>
        {
            var (valida, contentType, error) = await ValidacionImagen.ValidarAsync(foto);
            if (!valida) return Results.BadRequest(new { mensaje = error });

            await using var stream = foto.OpenReadStream();
            return Results.Ok(await service.ClasificarFotoAsync(stream, contentType));
        })
        .RequireRateLimiting("fotos")
        .DisableAntiforgery();
    }
}
