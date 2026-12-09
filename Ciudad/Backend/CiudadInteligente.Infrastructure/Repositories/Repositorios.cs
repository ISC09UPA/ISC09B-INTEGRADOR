using CiudadInteligente.Application;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Domain.Enums;
using CiudadInteligente.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CiudadInteligente.Infrastructure.Repositories;

// Repositorios (DAOs) con Entity Framework Core. Todos comparten el DbContext de la petición;
// los cambios se guardan juntos con IUnidadDeTrabajo.GuardarCambiosAsync().
// Las agregaciones (sumas, promedios) se hacen en memoria para que funcionen igual en SQLite y Azure SQL.

public class UnidadDeTrabajo : IUnidadDeTrabajo
{
    private readonly CiudadDbContext _db;
    public UnidadDeTrabajo(CiudadDbContext db) => _db = db;
    public Task GuardarCambiosAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);

    public async Task<bool> PuedeConectarAsync()
    {
        try { return await _db.Database.CanConnectAsync(); }
        catch { return false; }
    }
}

public class UsuarioRepository : IUsuarioRepository
{
    private readonly CiudadDbContext _db;
    public UsuarioRepository(CiudadDbContext db) => _db = db;

    public Task<Usuario?> ObtenerPorCorreoAsync(string correo)
    {
        var buscado = correo.Trim().ToLowerInvariant();
        return _db.Usuarios.FirstOrDefaultAsync(u => u.Correo.ToLower() == buscado);
    }

    public Task<Usuario?> ObtenerPorIdAsync(int id) =>
        _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);

    public Task<bool> ExisteCorreoAsync(string correo)
    {
        var buscado = correo.Trim().ToLowerInvariant();
        return _db.Usuarios.AnyAsync(u => u.Correo.ToLower() == buscado);
    }

    public void Agregar(Usuario usuario) => _db.Usuarios.Add(usuario);
}

public class CruceRepository : ICruceRepository
{
    private readonly CiudadDbContext _db;
    private readonly HashSet<byte> _activos;
    public CruceRepository(CiudadDbContext db, OpcionesCiudad opciones)
    {
        _db = db;
        _activos = opciones.NumerosCarrilesActivos();
    }

    public async Task<Cruce> ObtenerAsync()
    {
        // Solo se cargan los carriles que existen en la maqueta (Ciudad:CarrilesActivos).
        // Los demás siguen en la base pero no aparecen en la app ni cuentan para el algoritmo.
        var activos = _activos.ToList();
        var cruce = await _db.Cruces
            .Include(c => c.Carriles.Where(x => activos.Contains(x.Numero)))
            .OrderBy(c => c.Id)
            .FirstOrDefaultAsync();
        return cruce ?? throw new InvalidOperationException(
            "No hay ningún cruce en la base de datos. Revisa que se haya ejecutado la inicialización (DbSeeder).");
    }
}

public class EventoRepository : IEventoRepository
{
    private readonly CiudadDbContext _db;
    public EventoRepository(CiudadDbContext db) => _db = db;
    public void AgregarRango(IEnumerable<Evento> eventos) => _db.Eventos.AddRange(eventos);
}

public class ConteoHoraRepository : IConteoHoraRepository
{
    private readonly CiudadDbContext _db;
    private readonly HashSet<byte> _activos;
    public ConteoHoraRepository(CiudadDbContext db, OpcionesCiudad opciones)
    {
        _db = db;
        _activos = opciones.NumerosCarrilesActivos();
    }

    public async Task<ConteoHora> ObtenerOCrearAsync(DateTime horaUtc, byte carril, ModoSemaforo modo)
    {
        // primero en los cambios pendientes (varios eventos del mismo lote caen en la misma hora)
        var local = _db.ConteoHora.Local.FirstOrDefault(c => c.Hora == horaUtc && c.Carril == carril && c.Modo == modo);
        if (local != null) return local;

        var existente = await _db.ConteoHora.FirstOrDefaultAsync(c => c.Hora == horaUtc && c.Carril == carril && c.Modo == modo);
        if (existente != null) return existente;

        var nuevo = new ConteoHora { Hora = horaUtc, Carril = carril, Modo = modo };
        _db.ConteoHora.Add(nuevo);
        return nuevo;
    }

    public Task<List<ConteoHora>> ObtenerDesdeAsync(DateTime desdeUtc)
    {
        var activos = _activos.ToList();
        return _db.ConteoHora.AsNoTracking()
            .Where(c => c.Hora >= desdeUtc && activos.Contains(c.Carril))
            .OrderBy(c => c.Hora).ToListAsync();
    }
}

public class AlertaRepository : IAlertaRepository
{
    private readonly CiudadDbContext _db;
    public AlertaRepository(CiudadDbContext db) => _db = db;

    public Task<List<Alerta>> ObtenerAsync(int limite, bool soloPendientes)
    {
        var q = _db.Alertas.AsNoTracking();
        if (soloPendientes) q = q.Where(a => !a.Atendida);
        return q.OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Id).Take(limite).ToListAsync();
    }

    public Task<Alerta?> ObtenerPorIdAsync(int id) => _db.Alertas.FirstOrDefaultAsync(a => a.Id == id);

    public Task<Alerta?> ObtenerUltimaAsync(TipoAlerta? tipo = null)
    {
        var q = _db.Alertas.AsNoTracking();
        if (tipo.HasValue) q = q.Where(a => a.Tipo == tipo.Value);
        return q.OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Id).FirstOrDefaultAsync();
    }

    public Task<int> ContarPendientesAsync() => _db.Alertas.CountAsync(a => !a.Atendida);

    public Task<bool> ExisteRecienteAsync(TipoAlerta tipo, byte? carril, DateTime desdeUtc)
    {
        var q = _db.Alertas.Where(a => a.Tipo == tipo && a.Fecha >= desdeUtc);
        if (carril.HasValue) q = q.Where(a => a.Carril == carril.Value);
        return q.AnyAsync();
    }

    public async Task<int> MarcarTodasAtendidasAsync()
    {
        var pendientes = await _db.Alertas.Where(a => !a.Atendida).ToListAsync();
        foreach (var a in pendientes) a.Atendida = true;
        await _db.SaveChangesAsync();
        return pendientes.Count;
    }

    public void Agregar(Alerta alerta) => _db.Alertas.Add(alerta);
}

public class ReporteRepository : IReporteRepository
{
    private readonly CiudadDbContext _db;
    public ReporteRepository(CiudadDbContext db) => _db = db;

    public Task<List<Reporte>> ObtenerTodosAsync(EstadoIncidente? estado)
    {
        var q = _db.Reportes.AsNoTracking().Include(r => r.Usuario).AsQueryable();
        if (estado.HasValue) q = q.Where(r => r.Estado == estado.Value);
        return q.OrderByDescending(r => r.Fecha).Take(200).ToListAsync();
    }

    public Task<List<Reporte>> ObtenerDeUsuarioAsync(int usuarioId) =>
        _db.Reportes.AsNoTracking().Include(r => r.Usuario)
            .Where(r => r.UsuarioId == usuarioId)
            .OrderByDescending(r => r.Fecha)
            .Take(100)
            .ToListAsync();

    public Task<Reporte?> ObtenerPorIdAsync(int id) =>
        _db.Reportes.Include(r => r.Usuario).FirstOrDefaultAsync(r => r.Id == id);

    public void Agregar(Reporte reporte) => _db.Reportes.Add(reporte);
}

public class ComandoRepository : IComandoRepository
{
    private readonly CiudadDbContext _db;
    public ComandoRepository(CiudadDbContext db) => _db = db;

    public Task<List<Comando>> ObtenerPendientesAsync(string deviceId) =>
        _db.Comandos
            .Where(c => c.DeviceId == deviceId && c.Estado == EstadoComando.Pendiente)
            .OrderBy(c => c.Id)
            .Take(20)
            .ToListAsync();

    public Task<Comando?> ObtenerPorIdAsync(int id) => _db.Comandos.FirstOrDefaultAsync(c => c.Id == id);

    public Task<int> ContarPendientesAsync(string deviceId) =>
        _db.Comandos.CountAsync(c => c.DeviceId == deviceId && c.Estado == EstadoComando.Pendiente);

    public void Agregar(Comando comando) => _db.Comandos.Add(comando);
}

public class DispositivoNotificacionRepository : IDispositivoNotificacionRepository
{
    private readonly CiudadDbContext _db;
    public DispositivoNotificacionRepository(CiudadDbContext db) => _db = db;

    public Task<DispositivoNotificacion?> ObtenerPorTokenAsync(string token) =>
        _db.DispositivosNotificacion.FirstOrDefaultAsync(d => d.Token == token);

    public Task<List<DispositivoNotificacion>> ObtenerDeRolAsync(RolUsuario rol) =>
        _db.DispositivosNotificacion.AsNoTracking()
            .Include(d => d.Usuario)
            .Where(d => d.Usuario != null && d.Usuario.Rol == rol)
            .ToListAsync();

    public void Agregar(DispositivoNotificacion dispositivo) => _db.DispositivosNotificacion.Add(dispositivo);
    public void Eliminar(DispositivoNotificacion dispositivo) => _db.DispositivosNotificacion.Remove(dispositivo);
}
