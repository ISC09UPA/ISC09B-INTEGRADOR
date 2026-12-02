using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using ProyectoInteligente.Application.Common.Interfaces;
using ProyectoInteligente.Application.DTOs;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Domain.Entities;
using ProyectoInteligente.Domain.Enums;
using ProyectoInteligente.Infrastructure.Hubs;

namespace ProyectoInteligente.API.Controllers;

[ApiController]
[Route("api/v1/device")]
public class DeviceController(IAppDbContext db, IConfiguration config, IHubContext<ClinicHub> hub) : ControllerBase
{
    private bool KeyOk()
    {
        var expected = config["Device:ApiKey"];
        var sent = Request.Headers["X-Device-Key"].ToString();
        return !string.IsNullOrEmpty(expected) &&
               CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(sent));
    }

    [HttpPost("scan")]
    public async Task<IActionResult> Scan(ScanRequest req, CancellationToken ct)
    {
        if (!KeyOk()) return Unauthorized();

        var tag = await db.TagsRfid.FirstOrDefaultAsync(t => t.Uid == req.UidLeido, ct);
        var usuarioId = tag?.UsuarioId ?? await db.Usuarios
            .Where(u => u.Activo && u.Correo == req.UidLeido).Select(u => (int?)u.Id).FirstOrDefaultAsync(ct);

        var acceso = new Acceso
        {
            TagId = tag?.Id,
            UsuarioId = usuarioId,
            UidLeido = req.UidLeido,
            Presencia = req.Presencia,
            Resultado = req.Resultado,
            Motivo = req.Motivo,
            CreadoEn = req.CreadoEn?.ToUniversalTime() ?? DateTime.UtcNow,
            Sincronizado = true
        };
        db.Accesos.Add(acceso);

        if (req.Resultado == ResultadoAcceso.Denegado)
            db.Alertas.Add(new Alerta
            {
                Tipo = TipoAlerta.AccesoDenegado,
                Mensaje = $"Acceso denegado: {req.UidLeido} ({req.Motivo})",
                Acceso = acceso,
                CreadoEn = acceso.CreadoEn
            });

        string? codigo = null;
        if (req.Resultado == ResultadoAcceso.Concedido && usuarioId is int pacienteId)
        {
            var esPaciente = await db.Usuarios.AnyAsync(u => u.Id == pacienteId && u.Rol.Nombre == "paciente", ct);
            if (esPaciente)
            {
                var turno = await db.Turnos.FirstOrDefaultAsync(t => t.PacienteId == pacienteId && t.Estado != EstadoTurno.Finalizado, ct);
                if (turno == null)
                {
                    var desde = acceso.CreadoEn.AddHours(-2);
                    var hasta = acceso.CreadoEn.AddHours(4);
                    var cita = await db.Citas
                        .Where(c => c.PacienteId == pacienteId && c.Estado == EstadoCita.Agendada
                            && c.FechaHora >= desde && c.FechaHora <= hasta)
                        .OrderBy(c => c.FechaHora).FirstOrDefaultAsync(ct);

                    turno = new Turno
                    {
                        Codigo = "",
                        PacienteId = pacienteId,
                        CitaId = cita?.Id,
                        ConsultorioId = cita?.ConsultorioId ?? await db.Consultorios.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(ct),
                        LlegadaEn = acceso.CreadoEn
                    };
                    db.Turnos.Add(turno);
                    await db.SaveChangesAsync(ct);          // the identity Id is needed for the code
                    turno.Codigo = $"T-{turno.Id:000}";
                }
                codigo = turno.Codigo;
            }
        }

        await db.SaveChangesAsync(ct);
        if (codigo != null) await hub.ColaActualizada();
        if (req.Resultado == ResultadoAcceso.Denegado)
            await hub.Clients.Group("admin").SendAsync("alerta", new { tipo = "AccesoDenegado", mensaje = $"Acceso denegado: {req.UidLeido} ({req.Motivo})" });
        return Ok(new { acceso.Id, turno = codigo });
    }

    [HttpPost("occupancy")]
    public async Task<IActionResult> Occupancy(OccupancyRequest req, CancellationToken ct)
    {
        if (!KeyOk()) return Unauthorized();

        db.OcupacionesSala.Add(new OcupacionSala { Personas = req.Personas, FotoUrl = req.FotoUrl });

        var valor = await db.Configuraciones.Where(c => c.Clave == "capacidad_sala").Select(c => c.Valor).FirstOrDefaultAsync(ct);
        if (int.TryParse(valor, out var capacidad) && req.Personas >= capacidad
            && !await db.Alertas.AnyAsync(a => a.Tipo == TipoAlerta.SalaLlena && !a.Leida, ct))
            db.Alertas.Add(new Alerta { Tipo = TipoAlerta.SalaLlena, Mensaje = $"Sala llena: {req.Personas} personas (capacidad {capacidad})" });

        await db.SaveChangesAsync(ct);
        await hub.Ocupacion(req.Personas, capacidad);
        return Ok();
    }

    [HttpGet("users")]
    public async Task<IActionResult> Users(CancellationToken ct)
    {
        if (!KeyOk()) return Unauthorized();
        return Ok(await db.Usuarios.AsNoTracking().Where(u => u.Activo)
            .Select(u => new { u.Id, u.Nombre, u.Correo, Rol = u.Rol.Nombre }).ToListAsync(ct));
    }

    [HttpGet("queue")]
    public async Task<IActionResult> Queue(CancellationToken ct)
    {
        if (!KeyOk()) return Unauthorized();
        return Ok(await db.Turnos.AsNoTracking().Where(t => t.Estado != EstadoTurno.Finalizado)
            .OrderBy(t => t.LlegadaEn)
            .Select(t => new { t.Codigo, Paciente = t.Paciente.Nombre, Consultorio = t.Consultorio.Nombre, t.Estado })
            .ToListAsync(ct));
    }

    [HttpPost("occupancy/image")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> OccupancyImage(IFormFile image, [FromServices] IPeopleCounterService vision, [FromServices] IBlobStorageService blobs, CancellationToken ct)
    {
        if (!KeyOk()) return Unauthorized();
        if (image == null || image.Length == 0) return BadRequest("Debes enviar una imagen.");
        if (image.Length > 20 * 1024 * 1024) return BadRequest("La imagen supera los 20 MB.");

        await using var stream = image.OpenReadStream();
        var resultado = await vision.CountAsync(stream, ct);
        var personas = resultado.TotalPeople;

        await using var copia = image.OpenReadStream();
        var blobName = await blobs.UploadAsync(copia, image.ContentType, "sala", ct);

        db.OcupacionesSala.Add(new OcupacionSala { Personas = personas, FotoUrl = blobName });

        var valor = await db.Configuraciones.Where(c => c.Clave == "capacidad_sala").Select(c => c.Valor).FirstOrDefaultAsync(ct);
        if (int.TryParse(valor, out var capacidad) && personas >= capacidad
            && !await db.Alertas.AnyAsync(a => a.Tipo == TipoAlerta.SalaLlena && !a.Leida, ct))
            db.Alertas.Add(new Alerta { Tipo = TipoAlerta.SalaLlena, Mensaje = $"Sala llena: {personas} personas (capacidad {capacidad})" });

        await db.SaveChangesAsync(ct);
        await hub.Ocupacion(personas, capacidad);
        return Ok(new { personas });
    }
}
