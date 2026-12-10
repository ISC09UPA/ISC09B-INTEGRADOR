using AlimentadorInteligente.Application.DTOs;
using AlimentadorInteligente.Domain.Enums;

namespace AlimentadorInteligente.Application.Interfaces;

public interface IAuthService
{
    Task<AuthResponse> RegistrarAsync(RegistroRequest request, CancellationToken ct = default);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct = default);
    Task LogoutAsync(RefreshRequest request, CancellationToken ct = default);
    Task GuardarPushTokenAsync(PushTokenRequest request, CancellationToken ct = default);
    Task<YoDto> ObtenerYoAsync(CancellationToken ct = default);
    Task<PreferenciasDto> ObtenerPreferenciasAsync(CancellationToken ct = default);
    Task ActualizarPreferenciasAsync(ActualizarPreferenciasRequest request, CancellationToken ct = default);
}

/// <summary>Verifica el rol del usuario actual en un alimentador (RF-19).</summary>
public interface IAccesoAlimentador
{
    Task<RolAlimentador> RequerirAccesoAsync(int alimentadorId, CancellationToken ct = default);
    Task RequerirDuenoAsync(int alimentadorId, CancellationToken ct = default);
    /// <summary>Para SignalR, donde el usuario viene de la conexión y no de la petición HTTP.</summary>
    Task<bool> EsMiembroAsync(int alimentadorId, int usuarioId, CancellationToken ct = default);
}

/// <summary>Alta de las Raspberry Pi y de su clave (RNF-07).</summary>
public interface IGatewayService
{
    Task<IReadOnlyList<GatewayDto>> ListarAsync(CancellationToken ct = default);
    Task<GatewayClaveResponse> CrearAsync(CrearGatewayRequest request, CancellationToken ct = default);
    Task<GatewayClaveResponse> RegenerarClaveAsync(int id, CancellationToken ct = default);
}

public interface IAlimentadorService
{
    Task<IReadOnlyList<AlimentadorDto>> ListarAsync(CancellationToken ct = default);
    Task<AlimentadorDto> ObtenerAsync(int id, CancellationToken ct = default);
    Task<AlimentadorDto> CrearAsync(CrearAlimentadorRequest request, CancellationToken ct = default);
    Task<AlimentadorDto> ActualizarAsync(int id, ActualizarAlimentadorRequest request, CancellationToken ct = default);
    /// <summary>Liga el alimentador a una Raspberry Pi. Dueño del alimentador y propietario de la Pi.</summary>
    Task<AlimentadorDto> LigarGatewayAsync(int id, LigarGatewayRequest request, CancellationToken ct = default);
    /// <summary>Quita la Raspberry Pi del alimentador. Solo el dueño.</summary>
    Task<AlimentadorDto> DesligarGatewayAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<MiembroDto>> ListarMiembrosAsync(int id, CancellationToken ct = default);
    Task<MiembroDto> AgregarMiembroAsync(int id, AgregarMiembroRequest request, CancellationToken ct = default);
    Task CambiarRolAsync(int id, int usuarioId, CambiarRolRequest request, CancellationToken ct = default);
    Task QuitarMiembroAsync(int id, int usuarioId, CancellationToken ct = default);
}

public interface IMascotaService
{
    Task<IReadOnlyList<MascotaDto>> ListarAsync(int alimentadorId, CancellationToken ct = default);
    Task<MascotaDto> ObtenerAsync(int id, CancellationToken ct = default);
    Task<MascotaDto> CrearAsync(int alimentadorId, GuardarMascotaRequest request, CancellationToken ct = default);
    Task<MascotaDto> ActualizarAsync(int id, GuardarMascotaRequest request, CancellationToken ct = default);
    Task EliminarAsync(int id, CancellationToken ct = default);
}

public interface IHorarioService
{
    Task<IReadOnlyList<HorarioDto>> ListarAsync(int alimentadorId, CancellationToken ct = default);
    Task<HorarioDto> CrearAsync(int alimentadorId, GuardarHorarioRequest request, CancellationToken ct = default);
    Task<HorarioDto> ActualizarAsync(int id, GuardarHorarioRequest request, CancellationToken ct = default);
    Task EliminarAsync(int id, CancellationToken ct = default);
}

public interface IHistorialService
{
    Task<IReadOnlyList<VisitaDto>> ListarVisitasAsync(int mascotaId, DateTimeOffset? desde, DateTimeOffset? hasta, CancellationToken ct = default);
    Task<IReadOnlyList<ConsumoDiarioDto>> ConsumoDiarioAsync(int mascotaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default);
}

public interface IAlertaService
{
    Task<IReadOnlyList<AlertaDto>> ListarAsync(int alimentadorId, bool soloNoLeidas, CancellationToken ct = default);
    Task MarcarLeidaAsync(int id, CancellationToken ct = default);
    /// <summary>
    /// Crea la alerta, la manda por SignalR y la publica en la cola para el push y el correo.
    /// Uso interno (dispositivo y tareas).
    /// </summary>
    Task CrearAsync(int alimentadorId, int? mascotaId, TipoAlerta tipo, string mensaje, DateTimeOffset ocurridaEn, CancellationToken ct = default);
}

/// <summary>Identificación de la mascota por foto (Azure AI). Solo usuarios con sesión.</summary>
public interface IIdentificacionService
{
    /// <summary>
    /// Valida el tipo y el tamaño de la foto, la guarda en Blob Storage y devuelve la identificación con su
    /// URL de lectura.
    /// </summary>
    Task<IdentificacionDto> IdentificarAsync(
        Stream foto, string tipoContenido, long tamano, CancellationToken ct = default);
}

public interface IComandoService
{
    Task<ComandoDto> DispensarAsync(int alimentadorId, DispensarRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<ComandoDto>> ListarAsync(int alimentadorId, CancellationToken ct = default);
    Task<IReadOnlyList<ArtefactoOtaDto>> ListarArtefactosAsync(CancellationToken ct = default);
    /// <summary>Encola una actualización de firmware o modelo (RF-15). Solo el dueño.</summary>
    Task<ComandoDto> LanzarOtaAsync(int alimentadorId, LanzarOtaRequest request, CancellationToken ct = default);
}

/// <summary>Publicación de firmware y modelos para OTA (RF-15). Solo administradores (Usuario.EsAdministrador).</summary>
public interface IOtaService
{
    /// <summary>Sube el archivo al contenedor "ota", calcula SHA-256 y tamaño y registra el artefacto.</summary>
    Task<ArtefactoOtaDto> PublicarAsync(PublicarArtefactoRequest request, Stream contenido, CancellationToken ct = default);
    /// <summary>Borra un artefacto que ningún comando haya usado.</summary>
    Task EliminarAsync(int id, CancellationToken ct = default);
}

/// <summary>Endpoints que consume la Raspberry Pi (sección 8.2).</summary>
public interface IDispositivoService
{
    Task<ConfiguracionDispositivoDto?> ObtenerConfiguracionAsync(int gatewayId, int version, CancellationToken ct = default);
    Task<HeartbeatResponse> HeartbeatAsync(int gatewayId, HeartbeatRequest request, CancellationToken ct = default);
    /// <summary>La Pi terminó de vaciar su cola tras volver internet (RF-24).</summary>
    Task TerminarSincronizacionAsync(int gatewayId, CancellationToken ct = default);
    Task<LoteResponse> RegistrarVisitasAsync(int gatewayId, IReadOnlyList<VisitaDispositivoDto> visitas, CancellationToken ct = default);
    Task<LoteResponse> RegistrarEventosAsync(int gatewayId, IReadOnlyList<EventoDispositivoDto> eventos, CancellationToken ct = default);
    Task<IReadOnlyList<ComandoDispositivoDto>> ObtenerComandosAsync(int gatewayId, CancellationToken ct = default);
    Task ReportarResultadoAsync(int gatewayId, int comandoId, ResultadoComandoRequest request, CancellationToken ct = default);
    Task<SolicitudFotoResponse> SolicitarSubidaFotoAsync(int gatewayId, SolicitudFotoRequest request, CancellationToken ct = default);
    Task ConfirmarFotoAsync(int gatewayId, ConfirmarFotoRequest request, CancellationToken ct = default);
}

/// <summary>Lógica de las tareas programadas (BackgroundService).</summary>
public interface IMonitoreoService
{
    /// <summary>Ajuste nocturno de raciones (RF-16).</summary>
    Task AjustarRacionesAsync(CancellationToken ct = default);
    /// <summary>Alertas de alimentador / Raspberry Pi sin conexión (RF-17).</summary>
    Task RevisarConexionesAsync(CancellationToken ct = default);
    /// <summary>Cierra los comandos vencidos o sin respuesta para que la app no se quede esperando.</summary>
    Task RevisarComandosAsync(CancellationToken ct = default);
    /// <summary>No ha comido y baja de apetito (RF-17, RF-26).</summary>
    Task DetectarAnomaliasAsync(CancellationToken ct = default);
}

// --- Panel de administración (/api/admin). La política "Administrador" de la API protege el acceso. ---

/// <summary>Cifras generales del sistema para la portada del panel.</summary>
public interface IAdminResumenService
{
    Task<ResumenAdminDto> ObtenerAsync(CancellationToken ct = default);
}

/// <summary>Cuentas de usuario: rol de administrador y activación.</summary>
public interface IAdminUsuarioService
{
    Task<Pagina<UsuarioAdminDto>> ListarAsync(ConsultaUsuarios consulta, CancellationToken ct = default);
    Task<UsuarioAdminDetalleDto> ObtenerAsync(int id, CancellationToken ct = default);
    /// <summary>Nadie se quita su propio rol ni se le quita al último administrador activo.</summary>
    Task<UsuarioAdminDto> CambiarAdministradorAsync(int id, CambiarAdministradorRequest request, CancellationToken ct = default);
    /// <summary>Desactivar revoca los refresh tokens; mismas reglas que el rol.</summary>
    Task<UsuarioAdminDto> CambiarActivoAsync(int id, CambiarActivoRequest request, CancellationToken ct = default);
}

/// <summary>Consulta de cualquier alimentador sin ser su miembro.</summary>
public interface IAdminAlimentadorService
{
    Task<Pagina<AlimentadorAdminDto>> ListarAsync(ConsultaAlimentadores consulta, CancellationToken ct = default);
    Task<AlimentadorAdminDetalleDto> ObtenerAsync(int id, CancellationToken ct = default);
}

/// <summary>Raspberry Pi, ESP32, eventos y fotos dudosas.</summary>
public interface IAdminEmbebidosService
{
    Task<IReadOnlyList<GatewayAdminDto>> ListarGatewaysAsync(CancellationToken ct = default);
    /// <summary>Como IGatewayService.RegenerarClaveAsync pero para cualquier Pi, sin ser su propietario.</summary>
    Task<GatewayClaveResponse> RegenerarClaveAsync(int gatewayId, CancellationToken ct = default);
    Task<Pagina<EventoAdminDto>> ListarEventosAsync(ConsultaEventos consulta, CancellationToken ct = default);
    Task<Pagina<FotoDudosaAdminDto>> ListarFotosAsync(ConsultaFotos consulta, CancellationToken ct = default);
    /// <summary>Asigna la clase correcta a una foto dudosa para reentrenar el modelo (RF-14).</summary>
    Task<FotoDudosaAdminDto> RevisarFotoAsync(int id, RevisarFotoRequest request, CancellationToken ct = default);
}

/// <summary>Despliegues OTA masivos sin ser dueño de los alimentadores (RF-15).</summary>
public interface IAdminOtaService
{
    Task<DespliegueOtaResponse> DesplegarAsync(CrearDespliegueOtaRequest request, CancellationToken ct = default);
    Task<Pagina<ComandoAdminDto>> ListarAsync(ConsultaDespliegues consulta, CancellationToken ct = default);
    /// <summary>Solo una OTA pendiente (aún no entregada a la Pi); queda como fallida.</summary>
    Task<ComandoAdminDto> CancelarAsync(int id, CancellationToken ct = default);
}
