using CiudadInteligente.Application.DTOs;
using CiudadInteligente.Domain;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Domain.Enums;
using CiudadInteligente.Domain.Logica;

namespace CiudadInteligente.Application.Mappings;

// Entidad -> DTO (sin librerías externas)
public static class Mapeos
{
    public static string NivelDensidad(int indice) => FusionSensores.Nivel(indice);

    public static string ColorPorcentaje(int porcentaje) =>
        porcentaje >= 70 ? "red" : porcentaje >= 40 ? "yellow" : "green";

    public static string FormatearEspera(int segundos) =>
        $"{segundos / 60}:{segundos % 60:D2}";

    public static string NombreIncidente(TipoIncidente tipo) => tipo switch
    {
        TipoIncidente.VehiculoMalEstacionado => "Vehículo mal estacionado",
        TipoIncidente.Accidente => "Accidente",
        TipoIncidente.Obstruccion => "Obstrucción",
        _ => tipo.ToString()
    };

    public static string NombreEstado(EstadoIncidente estado) => estado switch
    {
        EstadoIncidente.Abierto => "Nuevo",
        EstadoIncidente.EnRevision => "En revisión",
        EstadoIncidente.Atendido => "Atendido",
        EstadoIncidente.Descartado => "Descartado",
        _ => estado.ToString()
    };

    public static string NombreFase(FaseSemaforo fase) =>
        fase == FaseSemaforo.NorteSur ? "Norte–Sur" : "Este–Oeste";

    public static CarrilDto ToDto(this Carril carril, FaseSemaforo faseActiva, bool emergencia) => new()
    {
        Numero = carril.Numero,
        Nombre = carril.Nombre,
        Vehiculos = carril.EnCola,
        EsperaSegundos = carril.EsperaSegundos,
        Espera = FormatearEspera(carril.EsperaSegundos),
        // el semáforo es verde si la fase activa del cruce es la de este carril
        Semaforo = carril.Fase == faseActiva ? "green" : "red",
        Densidad = carril.Densidad,
        IndiceCongestion = carril.IndiceCongestion,
        NivelDensidad = NivelDensidad(carril.IndiceCongestion),
        SensoresEnDesacuerdo = carril.SensoresEnDesacuerdo
    };

    public static EstadoCruceDto ToEstadoDto(this Cruce cruce, IReloj reloj, OpcionesCiudad opciones, int comandosPendientes)
    {
        var ahora = reloj.AhoraUtc;
        var carriles = cruce.Carriles
            .OrderBy(c => c.Numero)
            .Select(c => c.ToDto(cruce.FaseActiva, cruce.Emergencia))
            .ToList();

        var peor = carriles.OrderByDescending(c => c.IndiceCongestion).FirstOrDefault();
        string? titulo = null;
        string? detalle = null;
        if (peor != null && peor.IndiceCongestion >= 40)
        {
            titulo = peor.IndiceCongestion >= 70 ? "Congestión alta" : "Congestión moderada";
            detalle = $"Carril {peor.Nombre.ToLowerInvariant()} · {peor.Vehiculos} veh. · {peor.Espera} de espera";
        }

        int? haceSegundos = null;
        if (cruce.PeatonalSolicitado && cruce.PeatonalSolicitadoEn.HasValue)
            haceSegundos = Math.Max(0, (int)(ahora - cruce.PeatonalSolicitadoEn.Value).TotalSeconds);

        int? haceTelemetria = cruce.UltimaTelemetria.HasValue
            ? Math.Max(0, (int)(ahora - cruce.UltimaTelemetria.Value).TotalSeconds)
            : null;

        return new EstadoCruceDto
        {
            Nombre = cruce.Nombre,
            DeviceId = cruce.DeviceId,
            Adaptativo = cruce.Modo == ModoSemaforo.Adaptativo,
            Fase = cruce.FaseActiva.ToString(),
            Emergencia = cruce.Emergencia,
            TiempoVerdeSegundos = cruce.TiempoVerdeActual,
            TiempoVerdeNorteSur = cruce.TiempoVerdeNorteSur,
            TiempoVerdeEsteOeste = cruce.TiempoVerdeEsteOeste,
            PeatonalSolicitado = cruce.PeatonalSolicitado,
            PeatonalHaceSegundos = haceSegundos,
            AlertaTitulo = titulo,
            AlertaDetalle = detalle,
            DispositivoEnLinea = haceTelemetria.HasValue && haceTelemetria.Value <= opciones.SegundosDispositivoEnLinea,
            UltimaTelemetriaHaceSegundos = haceTelemetria,
            ComandosPendientes = comandosPendientes,
            ActualizadoEn = cruce.ActualizadoEn,
            Carriles = carriles
        };
    }

    public static AlertaDto ToDto(this Alerta alerta, IReloj reloj) => new()
    {
        Id = alerta.Id,
        Tipo = CodigosDb.ACodigo(alerta.Tipo),
        Titulo = alerta.Titulo,
        Detalle = alerta.Detalle,
        Hora = reloj.ALocal(alerta.Fecha).ToString("HH:mm"),
        Fecha = alerta.Fecha,
        Carril = alerta.Carril,
        Atendida = alerta.Atendida,
        Severidad = alerta.Severidad switch
        {
            SeveridadAlerta.Alta => "red",
            SeveridadAlerta.Media => "yellow",
            SeveridadAlerta.Ok => "green",
            _ => "blue"
        }
    };

    public static ReporteDto ToDto(this Reporte reporte, IReloj reloj, string? fotoUrl, string ubicacion)
    {
        var local = reloj.ALocal(reporte.Fecha);
        var hoy = reloj.AhoraLocal.Date;
        var fechaTexto = local.Date == hoy ? $"Hoy {local:HH:mm}"
            : local.Date == hoy.AddDays(-1) ? $"Ayer {local:HH:mm}"
            : local.ToString("dd/MM/yyyy HH:mm");

        return new ReporteDto
        {
            Id = reporte.Id,
            Folio = reporte.Folio,
            Tipo = reporte.TipoIncidente.ToString(),
            TipoIncidente = NombreIncidente(reporte.TipoIncidente),
            Clasificacion = reporte.Clasificacion ?? "Sin clasificar",
            Confianza = (int)Math.Round(reporte.Confianza ?? 0),
            Comentario = reporte.Comentario ?? string.Empty,
            FotoUrl = fotoUrl,
            Hora = local.ToString("HH:mm"),
            FechaTexto = fechaTexto,
            Fecha = reporte.Fecha,
            Estado = reporte.Estado.ToString(),
            EstadoTexto = NombreEstado(reporte.Estado),
            Atendido = reporte.Estado is EstadoIncidente.Atendido or EstadoIncidente.Descartado,
            Usuario = reporte.Usuario?.Nombre ?? string.Empty,
            Ubicacion = ubicacion
        };
    }

    public static UsuarioDto ToDto(this Usuario usuario) => new()
    {
        Id = usuario.Id,
        Nombre = usuario.Nombre,
        Correo = usuario.Correo,
        Rol = CodigosDb.ACodigo(usuario.Rol),
        Detalle = usuario.Detalle ?? usuario.Correo
    };

    public static ComandoDto ToDto(this Comando comando) => new()
    {
        Id = comando.Id,
        Tipo = CodigosDb.ACodigo(comando.Tipo),
        Datos = comando.Datos,
        Estado = CodigosDb.ACodigo(comando.Estado),
        Fecha = comando.Fecha
    };
}
