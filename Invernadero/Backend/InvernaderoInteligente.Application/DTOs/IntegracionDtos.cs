// DTOs de integración para los endpoints que consume el frontend.

public sealed record SensorValorDto(double Valor, string Unidad);

public sealed record LecturasActualesDto(
    SensorValorDto Suelo,
    SensorValorDto Temperatura,
    SensorValorDto Ambiente,
    SensorValorDto Luminosidad,
    DateTime ActualizadoEn);

public sealed record BombaEstadoDto(string Nombre, string Estado, int SegundosRestantes);

public sealed record EstadoRiegoDto(
    bool Automatico,
    double Umbral,
    double UmbralMin,
    double UmbralMax,
    int ManualSegundos,
    int ManualMin,
    int ManualMax,
    int ManualPaso,
    BombaEstadoDto Bomba);

public sealed record EventoRiegoDto(
    string Id,
    string Tipo,
    string FechaEtiqueta,
    int Mes,
    string Duracion,
    string Litros);

public sealed record DiaConsumoDto(string Etiqueta, double Litros);

public sealed record ConsumoDto(double TotalLitros, int Variacion, IReadOnlyList<DiaConsumoDto> Dias);

public sealed record PlantaDto(
    string Id,
    string Nombre,
    string Especie,
    string Ubicacion,
    bool EnLinea,
    string? DispositivoId,
    string ColorFoto);

public sealed record PlantasResponseDto(IReadOnlyList<PlantaDto> Plantas, string? PlantaActivaId);

public sealed record DispositivoDto(
    string Id,
    string Nombre,
    string Identificador,
    string Firmware,
    string Estado,
    bool Activo,
    bool EnLinea);

public sealed record AlertaDto(
    string Id,
    string Severidad,
    string Titulo,
    string Descripcion,
    string FechaEtiqueta,
    bool Leida,
    string Icono);

public sealed record FotoDto(string Id, string Etiqueta, string? Url, string Color);

public sealed record GaleriaResponseDto(IReadOnlyList<FotoDto> Fotos, FotoDto? FotoPlanta);

public sealed record PrediccionRegistroDto(
    int Id,
    string Dispositivo,
    string Maceta,
    string Regar,
    DateTime Fecha);

public sealed record PerfilDto(string NombreCompleto, string Email, string Rol, string RolDescripcion);

public sealed record PreferenciasDto(string Unidades, string Idioma, string Tema);

public sealed record NotificacionesDto(bool HumedadBaja, bool TemperaturaAlta, bool Desconexion, bool Recordatorios);

public sealed record ActuadoresEstadoDto(bool FocoEncendido, bool VentanasAbiertas, string BombaEstado);

public sealed record SeccionGuiaDto(string Titulo, string Texto);

public sealed record GuiaDto(string Titulo, IReadOnlyList<SeccionGuiaDto> Secciones);
