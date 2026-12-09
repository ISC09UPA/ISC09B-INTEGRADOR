using CiudadInteligente.Application.DTOs;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Application.Mappings;
using CiudadInteligente.Domain.Enums;
using CiudadInteligente.Domain.Logica;

namespace CiudadInteligente.Application.Services;

// Estado y control del cruce (microservicio de usuarios y dispositivos).
// Cada orden del administrador se refleja de inmediato en la base de datos
// y se manda como comando a la Raspberry, que confirma con un evento de telemetría.
public class CruceService : ICruceService
{
    private readonly ICruceRepository _cruces;
    private readonly IComandoRepository _comandos;
    private readonly IUnidadDeTrabajo _uow;
    private readonly ComandoService _comandoService;
    private readonly GeneradorAlertas _alertas;
    private readonly IReloj _reloj;
    private readonly OpcionesCiudad _opciones;

    public CruceService(
        ICruceRepository cruces,
        IComandoRepository comandos,
        IUnidadDeTrabajo uow,
        ComandoService comandoService,
        GeneradorAlertas alertas,
        IReloj reloj,
        OpcionesCiudad opciones)
    {
        _cruces = cruces;
        _comandos = comandos;
        _uow = uow;
        _comandoService = comandoService;
        _alertas = alertas;
        _reloj = reloj;
        _opciones = opciones;
    }

    public async Task<EstadoCruceDto> ObtenerEstadoAsync()
    {
        var cruce = await _cruces.ObtenerAsync();
        var pendientes = await _comandos.ContarPendientesAsync(cruce.DeviceId);
        return cruce.ToEstadoDto(_reloj, _opciones, pendientes);
    }

    public async Task<EstadoCruceDto> CambiarModoAsync(bool adaptativo, int? usuarioId)
    {
        var cruce = await _cruces.ObtenerAsync();

        cruce.Modo = adaptativo ? ModoSemaforo.Adaptativo : ModoSemaforo.Fijo;
        if (adaptativo) cruce.Emergencia = false;

        // En modo fijo las dos fases regresan al mismo tiempo de verde
        if (!adaptativo) AplicarTiemposFijos(cruce);
        else cruce.PlanEnviadoEn = null;     // que el siguiente dato recalcule el plan de inmediato
        cruce.ActualizadoEn = _reloj.AhoraUtc;
        await _uow.GuardarCambiosAsync();

        await _comandoService.CrearYEnviarAsync(cruce.DeviceId, TipoComando.CambioModo, new
        {
            modo = adaptativo ? "adaptativo" : "fijo",
            verdeNorteSur = cruce.TiempoVerdeNorteSur,
            verdeEsteOeste = cruce.TiempoVerdeEsteOeste
        }, usuarioId);

        return await ObtenerEstadoAsync();
    }

    // Control manual: pasa a modo fijo y fuerza la fase indicada
    public async Task<EstadoCruceDto> ForzarFaseAsync(FaseSemaforo fase, int? usuarioId)
    {
        var cruce = await _cruces.ObtenerAsync();

        cruce.Modo = ModoSemaforo.Fijo;
        cruce.Emergencia = false;
        AplicarTiemposFijos(cruce);
        cruce.CambiarFase(fase, _reloj.AhoraUtc);
        await _uow.GuardarCambiosAsync();

        await _comandoService.CrearYEnviarAsync(cruce.DeviceId, TipoComando.FaseManual,
            new { fase = fase.ToString() }, usuarioId);

        return await ObtenerEstadoAsync();
    }

    public async Task<EstadoCruceDto> EmergenciaAsync(bool activa, FaseSemaforo fase, int? usuarioId)
    {
        var cruce = await _cruces.ObtenerAsync();

        if (activa)
        {
            cruce.Modo = ModoSemaforo.Fijo;
            cruce.Emergencia = true;
            AplicarTiemposFijos(cruce);
            cruce.CambiarFase(fase, _reloj.AhoraUtc);
        }
        else
        {
            cruce.Emergencia = false;
            cruce.ActualizadoEn = _reloj.AhoraUtc;
        }
        await _uow.GuardarCambiosAsync();

        await _comandoService.CrearYEnviarAsync(cruce.DeviceId, TipoComando.Emergencia,
            new { activa, fase = fase.ToString() }, usuarioId);

        if (activa)
        {
            await _alertas.CrearAsync(TipoAlerta.Emergencia, SeveridadAlerta.Alta,
                "Paso de emergencia activado",
                $"Fase {Mapeos.NombreFase(fase)} con luz verde; las demás en rojo");
        }
        else
        {
            await _alertas.CrearAsync(TipoAlerta.Normal, SeveridadAlerta.Ok,
                "Emergencia terminada", "El cruce regresó a operación normal (modo fijo)", notificar: false);
        }

        return await ObtenerEstadoAsync();
    }

    private void AplicarTiemposFijos(Domain.Entities.Cruce cruce)
    {
        var plan = AlgoritmoAdaptativo.PlanFijo(_opciones.Semaforo);
        cruce.TiempoVerdeNorteSur = plan.VerdeNorteSur;
        cruce.TiempoVerdeEsteOeste = plan.VerdeEsteOeste;
    }

    public async Task<TraficoDto> ObtenerTraficoAsync()
    {
        var cruce = await _cruces.ObtenerAsync();
        var estado = cruce.ToEstadoDto(_reloj, _opciones, 0);

        var promedio = estado.Carriles.Count > 0
            ? (int)Math.Round(estado.Carriles.Average(c => c.IndiceCongestion))
            : 0;
        var maximo = estado.Carriles.Count > 0 ? estado.Carriles.Max(c => c.IndiceCongestion) : 0;
        // si una calle está muy cargada no se reporta "fluido" aunque el promedio sea bajo
        var referencia = Math.Max(promedio, maximo - 20);

        return new TraficoDto
        {
            Estado = cruce.Emergencia ? "Paso de emergencia"
                : referencia >= 70 ? "Tráfico alto"
                : referencia >= 40 ? "Tráfico moderado"
                : "Tráfico fluido",
            Color = cruce.Emergencia ? "red" : Mapeos.ColorPorcentaje(referencia),
            Hora = _reloj.AhoraLocal.ToString("HH:mm"),
            Emergencia = cruce.Emergencia,
            Carriles = estado.Carriles
        };
    }
}
