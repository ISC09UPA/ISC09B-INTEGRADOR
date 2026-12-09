using CiudadInteligente.Application.DTOs;
using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Application.Interfaces;

public interface IAuthService
{
    Task<ResultadoAuth> LoginAsync(LoginRequestDto request);
    Task<ResultadoAuth> RegistrarAsync(RegistroDto dto);
    Task<UsuarioDto?> ObtenerPerfilAsync(int usuarioId);
}

public interface ICruceService
{
    Task<EstadoCruceDto> ObtenerEstadoAsync();
    Task<EstadoCruceDto> CambiarModoAsync(bool adaptativo, int? usuarioId);
    Task<EstadoCruceDto> ForzarFaseAsync(FaseSemaforo fase, int? usuarioId);
    Task<EstadoCruceDto> EmergenciaAsync(bool activa, FaseSemaforo fase, int? usuarioId);
    Task<TraficoDto> ObtenerTraficoAsync();
}

public interface IDispositivoService
{
    Task<List<ComandoDto>> ObtenerComandosPendientesAsync(string deviceId);
    Task<bool> ConfirmarComandoAsync(string deviceId, int comandoId, bool exito);
    Task<string> GuardarCapturaAsync(string deviceId, Stream imagen, string contentType);
    Task<CamaraDto> ObtenerCamaraAsync();
    Task<bool> EsDispositivoConocidoAsync(string deviceId);
}

public interface ITelemetriaService
{
    Task<ResultadoTelemetria> ProcesarAsync(MensajeTelemetria mensaje, CancellationToken ct = default);
    Task<ResultadoTelemetria> ProcesarJsonAsync(string json, CancellationToken ct = default);
    MensajeTelemetria ConvertirLecturas(LecturasCruceDto lecturas);
    Task<bool> RevisarConexionDispositivoAsync(CancellationToken ct = default);   // alerta si la Raspberry deja de enviar datos
}

public interface IEstadisticasService
{
    Task<FlujoDto> ObtenerFlujoAsync();
    Task<PrediccionDto> ObtenerPrediccionAsync();
    Task<ComparativoDto> ObtenerComparativoAsync();
    Task<RelacionDto> ObtenerRelacionAsync();
}

public interface IAlertaService
{
    Task<List<AlertaDto>> ObtenerAsync(bool soloPendientes, int limite = 30);
    Task<ResumenAlertasDto> ObtenerResumenAsync();
    Task<bool> AtenderAsync(int id);
    Task<int> AtenderTodasAsync();
    Task NotificarAsync(int alertaId, CancellationToken ct = default);   // lo llama el consumidor de la cola "alertas"
    Task RegistrarDispositivoAsync(int usuarioId, string rol, RegistroNotificacionDto dto);
    Task EliminarDispositivoAsync(int usuarioId, string token);
}

public interface IReporteService
{
    Task<List<ReporteDto>> ObtenerTodosAsync(EstadoIncidente? estado);
    Task<List<ReporteDto>> ObtenerMiosAsync(int usuarioId);
    Task<ReporteDto?> ObtenerAsync(int id, int usuarioId, bool esAdmin);
    Task<ReporteDto> CrearAsync(CrearReporteDto dto, int usuarioId);
    Task<bool> CambiarEstadoAsync(int id, EstadoIncidente estado);
    Task<ClasificacionDto> ClasificarFotoAsync(Stream imagen, string contentType);
}
