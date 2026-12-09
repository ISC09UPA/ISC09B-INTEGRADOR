using System.Text.Json;
using CiudadInteligente.Application.DTOs;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Domain;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Domain.Enums;
using CiudadInteligente.Domain.Logica;

namespace CiudadInteligente.Application.Services;

// MICROSERVICIO DE TELEMETRÍA
// Procesa cada mensaje de la cola "telemetria" (en Azure lo invoca la Function App;
// en local, el consumidor en memoria):
//   1. guarda los eventos crudos (tabla Eventos)
//   2. actualiza ConteoHora (vehículos y espera promedio por hora/carril/modo)
//   3. actualiza el estado actual del cruce y sus carriles
//   4. fusiona sensores (IR + cámara) y, en modo adaptativo, recalcula el plan de verdes
//   5. genera alertas de congestión
public class TelemetriaService : ITelemetriaService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ICruceRepository _cruces;
    private readonly IEventoRepository _eventos;
    private readonly IConteoHoraRepository _conteos;
    private readonly IComandoRepository _comandos;
    private readonly IAlertaRepository _alertasRepo;
    private readonly IUnidadDeTrabajo _uow;
    private readonly ComandoService _comandoService;
    private readonly GeneradorAlertas _alertas;
    private readonly IReloj _reloj;
    private readonly OpcionesCiudad _opciones;

    public TelemetriaService(
        ICruceRepository cruces,
        IEventoRepository eventos,
        IConteoHoraRepository conteos,
        IComandoRepository comandos,
        IAlertaRepository alertasRepo,
        IUnidadDeTrabajo uow,
        ComandoService comandoService,
        GeneradorAlertas alertas,
        IReloj reloj,
        OpcionesCiudad opciones)
    {
        _cruces = cruces;
        _eventos = eventos;
        _conteos = conteos;
        _comandos = comandos;
        _alertasRepo = alertasRepo;
        _uow = uow;
        _comandoService = comandoService;
        _alertas = alertas;
        _reloj = reloj;
        _opciones = opciones;
    }

    // Acepta: { deviceId, eventos: [...] }  ·  un evento suelto { tipo, ... }  ·  formato anterior { carriles: [...] }
    public async Task<ResultadoTelemetria> ProcesarJsonAsync(string json, CancellationToken ct = default)
    {
        MensajeTelemetria? mensaje;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object) throw new FormatException("El mensaje debe ser un objeto JSON");

            if (TienePropiedad(raiz, "eventos"))
            {
                mensaje = raiz.Deserialize<MensajeTelemetria>(Json);
            }
            else if (TienePropiedad(raiz, "tipo"))
            {
                var evento = raiz.Deserialize<EventoTelemetriaDto>(Json)!;
                string? deviceId = TienePropiedad(raiz, "deviceId", out var d) ? d.GetString() : null;
                mensaje = new MensajeTelemetria { DeviceId = deviceId, Eventos = { evento } };
            }
            else if (TienePropiedad(raiz, "carriles"))
            {
                var lecturas = raiz.Deserialize<LecturasCruceDto>(Json)!;
                mensaje = ConvertirLecturas(lecturas);
            }
            else
            {
                throw new FormatException("Formato de telemetría no reconocido");
            }
        }
        catch (JsonException ex)
        {
            throw new FormatException("JSON de telemetría inválido: " + ex.Message, ex);
        }

        return await ProcesarAsync(mensaje ?? new MensajeTelemetria(), ct);
    }

    public MensajeTelemetria ConvertirLecturas(LecturasCruceDto lecturas)
    {
        var ahora = _reloj.AhoraUtc;
        return new MensajeTelemetria
        {
            DeviceId = lecturas.DeviceId,
            Eventos = lecturas.Carriles.Select(l => new EventoTelemetriaDto
            {
                Tipo = "lectura",
                Fecha = ahora,
                NombreCarril = l.Carril,
                EnCola = l.VehiculosEnCola,
                Vehiculos = l.VehiculosPasaron,
                EsperaSeg = l.EsperaSegundos,
                Densidad = l.Densidad
            }).ToList()
        };
    }

    public async Task<ResultadoTelemetria> ProcesarAsync(MensajeTelemetria mensaje, CancellationToken ct = default)
    {
        var resultado = new ResultadoTelemetria();
        if (mensaje.Eventos.Count == 0) return resultado;

        var cruce = await _cruces.ObtenerAsync();
        var ahora = _reloj.AhoraUtc;
        var deviceId = string.IsNullOrWhiteSpace(mensaje.DeviceId) ? cruce.DeviceId : mensaje.DeviceId.Trim();

        var registros = new List<Evento>();
        var huboEstado = false;
        DateTime? ultimaFecha = null;

        foreach (var ev in mensaje.Eventos.OrderBy(e => e.Fecha ?? ahora))
        {
            var tipo = (ev.Tipo ?? string.Empty).Trim().ToLowerInvariant();
            var fecha = NormalizarFecha(ev.Fecha, ahora);
            var vigente = (ahora - fecha).TotalSeconds <= _opciones.SegundosEventoVigente;
            var carril = ev.Carril.HasValue ? cruce.CarrilPorNumero(ev.Carril.Value)
                : !string.IsNullOrWhiteSpace(ev.NombreCarril) ? cruce.CarrilPorNombre(ev.NombreCarril) : null;
            var modo = CodigosDb.TryDeCodigo<ModoSemaforo>(ev.Modo, out var m) ? m : cruce.Modo;
            var aceptado = true;

            switch (tipo)
            {
                case "llegada":
                    if (carril is null) { aceptado = false; break; }
                    if (vigente) carril.EnCola = Math.Max(0, ev.EnCola ?? carril.EnCola + 1);
                    break;

                case "paso":
                {
                    if (carril is null) { aceptado = false; break; }
                    var conteo = await _conteos.ObtenerOCrearAsync(ConteoHora.RedondearHora(fecha), carril.Numero, modo);
                    conteo.Vehiculos += 1;
                    if (ev.EsperaSeg is > 0) conteo.RegistrarEspera(ev.EsperaSeg.Value);
                    if (vigente)
                    {
                        carril.EnCola = Math.Max(0, ev.EnCola ?? carril.EnCola - 1);
                        if (ev.EsperaSeg.HasValue) carril.EsperaSegundos = (int)Math.Round(ev.EsperaSeg.Value);
                    }
                    break;
                }

                case "lectura":
                {
                    if (carril is null) { aceptado = false; break; }
                    var vehiculos = Math.Max(0, ev.Vehiculos ?? 0);
                    if (vehiculos > 0 || ev.EsperaSeg.HasValue || ev.Densidad.HasValue)
                    {
                        var conteo = await _conteos.ObtenerOCrearAsync(ConteoHora.RedondearHora(fecha), carril.Numero, modo);
                        conteo.Vehiculos += vehiculos;
                        if (ev.EsperaSeg is > 0) conteo.RegistrarEspera(ev.EsperaSeg.Value, Math.Max(1, vehiculos));
                        if (ev.Densidad.HasValue) conteo.RegistrarDensidad(Math.Clamp(ev.Densidad.Value, 0, 100));
                    }
                    if (vigente)
                    {
                        if (ev.EnCola.HasValue) carril.EnCola = Math.Max(0, ev.EnCola.Value);
                        if (ev.EsperaSeg.HasValue) carril.EsperaSegundos = (int)Math.Round(ev.EsperaSeg.Value);
                        if (ev.Densidad.HasValue)
                        {
                            carril.Densidad = Math.Clamp(ev.Densidad.Value, 0, 100);
                            carril.DensidadActualizadaEn = fecha;
                        }
                    }
                    break;
                }

                case "fase":
                    if (!Enum.TryParse<FaseSemaforo>(ev.Fase, true, out var fase)) { aceptado = false; break; }
                    if (vigente) cruce.CambiarFase(fase, ahora);
                    break;

                case "boton_peatonal":
                    if (vigente)
                    {
                        cruce.PeatonalSolicitado = true;
                        cruce.PeatonalSolicitadoEn = fecha;
                    }
                    break;

                case "cambio_modo":
                    // La Raspberry avisa que cambió de modo (por ejemplo, temporizador de respaldo sin internet)
                    if (!CodigosDb.TryDeCodigo<ModoSemaforo>(ev.Modo, out var nuevoModo)) { aceptado = false; break; }
                    if (vigente) cruce.Modo = nuevoModo;
                    break;

                case "comando_confirmado":
                    if (ev.ComandoId is null) { aceptado = false; break; }
                    var comando = await _comandos.ObtenerPorIdAsync(ev.ComandoId.Value);
                    if (comando != null)
                    {
                        comando.Estado = EstadoComando.Confirmado;
                        comando.ActualizadoEn = ahora;
                    }
                    break;

                default:
                    aceptado = false;
                    break;
            }

            if (!aceptado)
            {
                resultado.EventosIgnorados++;
                continue;
            }

            registros.Add(new Evento
            {
                DeviceId = Recortar(deviceId, 50),
                Fecha = fecha,
                Tipo = tipo,
                Carril = carril?.Numero ?? (ev.Carril is >= 0 and <= 255 ? (byte)ev.Carril.Value : null),
                Modo = ev.Modo is null ? null : CodigosDb.ACodigo(modo),
                Fase = ev.Fase,
                EnCola = ev.EnCola,
                EsperaSeg = ev.EsperaSeg.HasValue ? Math.Round(ev.EsperaSeg.Value, 2) : null,
                Densidad = ev.Densidad,
                Vehiculos = ev.Vehiculos
            });
            resultado.EventosProcesados++;
            if (vigente) huboEstado = true;
            if (ultimaFecha is null || fecha > ultimaFecha) ultimaFecha = fecha;
        }

        _eventos.AgregarRango(registros);

        if (ultimaFecha.HasValue && (cruce.UltimaTelemetria is null || ultimaFecha > cruce.UltimaTelemetria))
            cruce.UltimaTelemetria = ultimaFecha;

        if (huboEstado)
        {
            AplicarFusion(cruce, ahora);
            cruce.ActualizadoEn = ahora;
        }

        await _uow.GuardarCambiosAsync(ct);

        if (huboEstado)
        {
            resultado.PlanEnviado = await AjustarPlanAdaptativoAsync(cruce, ahora);
            resultado.AlertasCreadas.AddRange(await RevisarAlertasAsync(cruce, ahora, ct));
        }

        return resultado;
    }

    // Si la Raspberry dejó de enviar datos (sin internet, apagada) se avisa una vez al administrador.
    // Mientras tanto la Raspberry sigue operando con su temporizador local y guarda los eventos
    // para sincronizarlos al reconectar.
    public async Task<bool> RevisarConexionDispositivoAsync(CancellationToken ct = default)
    {
        var cruce = await _cruces.ObtenerAsync();
        if (cruce.UltimaTelemetria is null) return false;

        var ahora = _reloj.AhoraUtc;
        var sinDatos = ahora - cruce.UltimaTelemetria.Value;
        if (sinDatos.TotalSeconds < _opciones.SegundosDispositivoEnLinea * 3) return false;
        if (sinDatos.TotalHours > 24) return false;     // maqueta guardada: no insistir

        if (await _alertasRepo.ExisteRecienteAsync(TipoAlerta.Dispositivo, null, cruce.UltimaTelemetria.Value)) return false;

        await _alertas.CrearAsync(TipoAlerta.Dispositivo, SeveridadAlerta.Media,
            "Raspberry sin conexión",
            $"{cruce.DeviceId} no envía datos desde hace {(int)sinDatos.TotalMinutes} min. " +
            "El semáforo sigue con su temporizador local de respaldo.", ct: ct);
        return true;
    }

    // ---------------- Fusión de sensores ----------------
    private void AplicarFusion(Cruce cruce, DateTime ahora)
    {
        foreach (var carril in cruce.Carriles)
        {
            // si la cámara no ha mandado densidad en 2 minutos se ignora (solo IR)
            int? densidad = carril.DensidadActualizadaEn.HasValue && (ahora - carril.DensidadActualizadaEn.Value).TotalSeconds <= 120
                ? carril.Densidad
                : null;

            var fusion = FusionSensores.Calcular(carril.EnCola, densidad, _opciones.Semaforo.CapacidadCarril);
            carril.IndiceCongestion = fusion.Indice;
            carril.SensoresEnDesacuerdo = fusion.EnDesacuerdo;
            carril.ActualizadoEn = ahora;
        }
    }

    // ---------------- Algoritmo adaptativo ----------------
    private async Task<bool> AjustarPlanAdaptativoAsync(Cruce cruce, DateTime ahora)
    {
        if (cruce.Modo != ModoSemaforo.Adaptativo || cruce.Emergencia) return false;
        if (cruce.PlanEnviadoEn.HasValue && (ahora - cruce.PlanEnviadoEn.Value).TotalSeconds < _opciones.SegundosEntrePlanes)
            return false;

        var conteos = await _conteos.ObtenerDesdeAsync(ConteoHora.RedondearHora(ahora).AddHours(-3));
        var tendenciaNS = AlgoritmoAdaptativo.FactorTendencia(VehiculosPorHora(conteos, cruce, FaseSemaforo.NorteSur, ahora));
        var tendenciaEO = AlgoritmoAdaptativo.FactorTendencia(VehiculosPorHora(conteos, cruce, FaseSemaforo.EsteOeste, ahora));

        var plan = AlgoritmoAdaptativo.Calcular(
            cruce.Carriles.Select(c => new DemandaCarril(c.Fase, c.EnCola, c.IndiceCongestion)),
            tendenciaNS, tendenciaEO, _opciones.Semaforo);

        if (!AlgoritmoAdaptativo.CambioSignificativo(cruce.TiempoVerdeNorteSur, cruce.TiempoVerdeEsteOeste, plan))
            return false;

        cruce.TiempoVerdeNorteSur = plan.VerdeNorteSur;
        cruce.TiempoVerdeEsteOeste = plan.VerdeEsteOeste;
        cruce.PlanEnviadoEn = ahora;
        cruce.ActualizadoEn = ahora;
        await _uow.GuardarCambiosAsync();

        await _comandoService.CrearYEnviarAsync(cruce.DeviceId, TipoComando.PlanAdaptativo, new
        {
            verdeNorteSur = plan.VerdeNorteSur,
            verdeEsteOeste = plan.VerdeEsteOeste,
            faseRecomendada = plan.FaseRecomendada.ToString(),
            explicacion = plan.Explicacion
        }, usuarioId: null);
        return true;
    }

    // Vehículos por hora de una fase en las últimas horas (la hora en curso se escala a 60 min)
    private static List<int> VehiculosPorHora(List<ConteoHora> conteos, Cruce cruce, FaseSemaforo fase, DateTime ahora)
    {
        var numeros = cruce.Carriles.Where(c => c.Fase == fase).Select(c => c.Numero).ToHashSet();
        var horaActual = ConteoHora.RedondearHora(ahora);
        var minutos = Math.Max(1, (ahora - horaActual).TotalMinutes);

        return conteos
            .Where(c => numeros.Contains(c.Carril))
            .GroupBy(c => c.Hora)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var total = g.Sum(c => c.Vehiculos);
                if (g.Key == horaActual)
                {
                    if (minutos < 10) return -1;        // muy poco tiempo para extrapolar
                    total = (int)Math.Round(total * 60 / minutos);
                }
                return total;
            })
            .Where(v => v >= 0)
            .ToList();
    }

    // ---------------- Alertas ----------------
    private async Task<List<int>> RevisarAlertasAsync(Cruce cruce, DateTime ahora, CancellationToken ct)
    {
        var creadas = new List<int>();
        var umbral = _opciones.UmbralAlertaCongestion;

        foreach (var carril in cruce.Carriles.Where(c => c.IndiceCongestion >= umbral).OrderByDescending(c => c.IndiceCongestion))
        {
            var desde = ahora.AddMinutes(-_opciones.MinutosEntreAlertasCongestion);
            if (await _alertasRepo.ExisteRecienteAsync(TipoAlerta.Congestion, carril.Numero, desde)) continue;

            var alerta = await _alertas.CrearAsync(TipoAlerta.Congestion, SeveridadAlerta.Alta,
                $"Congestión alta · carril {carril.Nombre.ToLowerInvariant()}",
                $"{carril.EnCola} vehículos en cola, índice {carril.IndiceCongestion} % (sensores IR + cámara)",
                carril.Numero, notificar: true, ct);
            creadas.Add(alerta.Id);
        }

        // Sensores en desacuerdo: aviso informativo (sin push) como máximo cada 30 min por carril
        foreach (var carril in cruce.Carriles.Where(c => c.SensoresEnDesacuerdo))
        {
            if (await _alertasRepo.ExisteRecienteAsync(TipoAlerta.Camara, carril.Numero, ahora.AddMinutes(-30))) continue;
            var alerta = await _alertas.CrearAsync(TipoAlerta.Camara, SeveridadAlerta.Info,
                $"Sensores en desacuerdo · carril {carril.Nombre.ToLowerInvariant()}",
                $"IR: {carril.EnCola} vehículos · cámara: {carril.Densidad} % de densidad. Revisar sensor o lente.",
                carril.Numero, notificar: false, ct);
            creadas.Add(alerta.Id);
        }

        // Flujo normalizado después de una congestión
        if (cruce.Carriles.All(c => c.IndiceCongestion < 40))
        {
            var ultimaCongestion = await _alertasRepo.ObtenerUltimaAsync(TipoAlerta.Congestion);
            if (ultimaCongestion != null && ultimaCongestion.Fecha >= ahora.AddHours(-2))
            {
                var ultimaNormal = await _alertasRepo.ObtenerUltimaAsync(TipoAlerta.Normal);
                if (ultimaNormal is null || ultimaNormal.Fecha < ultimaCongestion.Fecha)
                {
                    var promedio = (int)Math.Round(cruce.Carriles.Average(c => c.EsperaSegundos));
                    var alerta = await _alertas.CrearAsync(TipoAlerta.Normal, SeveridadAlerta.Ok,
                        "Flujo normalizado", $"Todos los carriles bajo 40 %; espera promedio {promedio} s",
                        notificar: false, ct: ct);
                    creadas.Add(alerta.Id);
                }
            }
        }

        return creadas;
    }

    private static DateTime NormalizarFecha(DateTime? fecha, DateTime ahora)
    {
        if (fecha is null) return ahora;
        var utc = fecha.Value.Kind switch
        {
            DateTimeKind.Utc => fecha.Value,
            DateTimeKind.Local => fecha.Value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(fecha.Value, DateTimeKind.Utc)
        };
        // reloj de la Raspberry adelantado: se usa la hora de recepción
        return utc > ahora.AddMinutes(2) ? ahora : utc;
    }

    private static bool TienePropiedad(JsonElement raiz, string nombre) => TienePropiedad(raiz, nombre, out _);

    private static bool TienePropiedad(JsonElement raiz, string nombre, out JsonElement valor)
    {
        foreach (var p in raiz.EnumerateObject())
        {
            if (string.Equals(p.Name, nombre, StringComparison.OrdinalIgnoreCase))
            {
                valor = p.Value;
                return true;
            }
        }
        valor = default;
        return false;
    }

    private static string Recortar(string texto, int max) => texto.Length <= max ? texto : texto[..max];
}
