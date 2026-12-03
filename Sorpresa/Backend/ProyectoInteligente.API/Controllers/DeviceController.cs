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
public class DeviceController(IAppDbContext db, IConfiguration config, IHubContext<ClinicHub> hub, IOcupacionService ocupacion) : ControllerBase
{
    private bool KeyOk()
    {
        var expected = config["Device:ApiKey"];
        var sent = Request.Headers["X-Device-Key"].ToString();
        return !string.IsNullOrEmpty(expected) &&
               CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(sent));
    }

    // late = the patient has appointments around now and every one of them is past the tolerance
    private async Task<(bool Tarde, Cita? Cita)> EvaluarCita(int pacienteId, DateTime ahora, CancellationToken ct)
    {
        var activo = await db.Turnos.AnyAsync(t => t.PacienteId == pacienteId && t.Estado != EstadoTurno.Finalizado, ct);
        if (activo) return (false, null);

        var tolerancia = config.GetValue("Citas:ToleranciaMin", 15);
        var citas = await db.Citas
            .Where(c => c.PacienteId == pacienteId && c.Estado == EstadoCita.Agendada
                && c.FechaHora >= ahora.AddHours(-2) && c.FechaHora <= ahora.AddHours(4))
            .OrderBy(c => c.FechaHora).ToListAsync(ct);
        var vigente = citas.FirstOrDefault(c => ahora <= c.FechaHora.AddMinutes(tolerancia));
        return (citas.Count > 0 && vigente == null, vigente);
    }

    // the scan text can be a tag uid, an email, or "APP-<user id>" from the phone app
    private async Task<int?> BuscarUsuarioId(string uid, CancellationToken ct)
    {
        if (uid.StartsWith("APP-", StringComparison.OrdinalIgnoreCase) && int.TryParse(uid[4..], out var id))
            return await db.Usuarios.Where(u => u.Activo && u.Id == id).Select(u => (int?)u.Id).FirstOrDefaultAsync(ct);
        return await db.Usuarios.Where(u => u.Activo && u.Correo == uid).Select(u => (int?)u.Id).FirstOrDefaultAsync(ct);
    }

    // the Pi asks this before opening the door
    [HttpGet("late")]
    public async Task<IActionResult> Late([FromQuery] string correo, CancellationToken ct)
    {
        if (!KeyOk()) return Unauthorized();
        var uid = await db.Usuarios.Where(u => u.Activo && u.Correo == correo)
            .Select(u => (int?)u.Id).FirstOrDefaultAsync(ct);
        if (uid is not int pid) return Ok(new { tarde = false });

        var (tarde, _) = await EvaluarCita(pid, DateTime.UtcNow, ct);
        return Ok(new { tarde });
    }

    [HttpPost("scan")]
    public async Task<IActionResult> Scan(ScanRequest req, CancellationToken ct)
    {
        if (!KeyOk()) return Unauthorized();

        var tag = await db.TagsRfid.FirstOrDefaultAsync(t => t.Uid == req.UidLeido, ct);
        var usuarioId = tag?.UsuarioId ?? await BuscarUsuarioId(req.UidLeido, ct);

        var creado = req.CreadoEn?.ToUniversalTime() ?? DateTime.UtcNow;
        var resultado = req.Resultado;
        var motivo = req.Motivo;
        Cita? cita = null;

        // safety net: also covers scans that were queued while the Pi was offline
        if (resultado == ResultadoAcceso.Concedido && usuarioId is int pid)
        {
            var (tarde, vigente) = await EvaluarCita(pid, creado, ct);
            cita = vigente;
            if (tarde)
            {
                resultado = ResultadoAcceso.Denegado;
                motivo = "Llegada tarde";
            }
        }

        var acceso = new Acceso
        {
            TagId = tag?.Id,
            UsuarioId = usuarioId,
            UidLeido = req.UidLeido,
            Presencia = req.Presencia,
            Resultado = resultado,
            Motivo = motivo,
            CreadoEn = creado,
            Sincronizado = true
        };
        db.Accesos.Add(acceso);

        if (resultado == ResultadoAcceso.Denegado)
            db.Alertas.Add(new Alerta
            {
                Tipo = TipoAlerta.AccesoDenegado,
                Mensaje = $"Acceso denegado: {req.UidLeido} ({motivo})",
                Acceso = acceso,
                CreadoEn = acceso.CreadoEn
            });

        string? codigo = null;
        if (resultado == ResultadoAcceso.Concedido && usuarioId is int pacienteId)
        {
            var esPaciente = await db.Usuarios.AnyAsync(u => u.Id == pacienteId && u.Rol.Nombre == "paciente", ct);
            if (esPaciente)
            {
                var turno = await db.Turnos.FirstOrDefaultAsync(t => t.PacienteId == pacienteId && t.Estado != EstadoTurno.Finalizado, ct);
                if (turno == null)
                {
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
        if (resultado == ResultadoAcceso.Denegado)
            await hub.Clients.Group("admin").SendAsync("alerta", new { tipo = "AccesoDenegado", mensaje = $"Acceso denegado: {req.UidLeido} ({motivo})" });

        return Ok(new
        {
            acceso.Id,
            turno = codigo,
            resultado = resultado.ToString(),
            mensaje = resultado == ResultadoAcceso.Denegado ? $"Acceso denegado: {motivo}" : "Acceso concedido"
        });
    }

    [HttpPost("occupancy")]
    public async Task<IActionResult> Occupancy(OccupancyRequest req, CancellationToken ct)
    {
        if (!KeyOk()) return Unauthorized();

        await ocupacion.RegistrarAsync(req.Personas, req.FotoUrl, ct);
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

        await ocupacion.RegistrarAsync(personas, blobName, ct);
        return Ok(new { personas });
    }
}
