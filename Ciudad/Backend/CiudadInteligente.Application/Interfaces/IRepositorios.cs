using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Application.Interfaces;

// Todos los repositorios comparten el mismo DbContext por petición.
// Los métodos "Agregar" solo preparan el cambio; se guarda con IUnidadDeTrabajo.
public interface IUnidadDeTrabajo
{
    Task GuardarCambiosAsync(CancellationToken ct = default);
    Task<bool> PuedeConectarAsync();
}

public interface IUsuarioRepository
{
    Task<Usuario?> ObtenerPorCorreoAsync(string correo);
    Task<Usuario?> ObtenerPorIdAsync(int id);
    Task<bool> ExisteCorreoAsync(string correo);
    void Agregar(Usuario usuario);
}

public interface ICruceRepository
{
    Task<Cruce> ObtenerAsync();          // cruce con sus carriles (con seguimiento de cambios)
}

public interface IEventoRepository
{
    void AgregarRango(IEnumerable<Evento> eventos);
}

public interface IConteoHoraRepository
{
    // Busca la fila (Hora, Carril, Modo); si no existe la crea (pendiente de guardar)
    Task<ConteoHora> ObtenerOCrearAsync(DateTime horaUtc, byte carril, ModoSemaforo modo);
    Task<List<ConteoHora>> ObtenerDesdeAsync(DateTime desdeUtc);
}

public interface IAlertaRepository
{
    Task<List<Alerta>> ObtenerAsync(int limite, bool soloPendientes);
    Task<Alerta?> ObtenerPorIdAsync(int id);
    Task<Alerta?> ObtenerUltimaAsync(TipoAlerta? tipo = null);
    Task<int> ContarPendientesAsync();
    Task<bool> ExisteRecienteAsync(TipoAlerta tipo, byte? carril, DateTime desdeUtc);
    Task<int> MarcarTodasAtendidasAsync();
    void Agregar(Alerta alerta);
}

public interface IReporteRepository
{
    Task<List<Reporte>> ObtenerTodosAsync(EstadoIncidente? estado);
    Task<List<Reporte>> ObtenerDeUsuarioAsync(int usuarioId);
    Task<Reporte?> ObtenerPorIdAsync(int id);
    void Agregar(Reporte reporte);
}

public interface IComandoRepository
{
    Task<List<Comando>> ObtenerPendientesAsync(string deviceId);
    Task<Comando?> ObtenerPorIdAsync(int id);
    Task<int> ContarPendientesAsync(string deviceId);
    void Agregar(Comando comando);
}

public interface IDispositivoNotificacionRepository
{
    Task<DispositivoNotificacion?> ObtenerPorTokenAsync(string token);
    Task<List<DispositivoNotificacion>> ObtenerDeRolAsync(RolUsuario rol);
    void Agregar(DispositivoNotificacion dispositivo);
    void Eliminar(DispositivoNotificacion dispositivo);
}
