namespace CiudadInteligente.Application.DTOs;

// ================================================================
// CONTRATO DE TELEMETRÍA (Raspberry -> IoT Hub -> cola "telemetria")
// Ver Docs/CONTRATO_TELEMETRIA.md
// ================================================================
//
// Un mensaje puede traer un solo evento o un lote (útil para sincronizar
// lo que la Raspberry guardó mientras estuvo sin internet):
// {
//   "deviceId": "raspberry-cruce-01",
//   "eventos": [
//     { "tipo": "llegada", "fecha": "2026-11-12T20:15:03Z", "carril": 1, "enCola": 5 },
//     { "tipo": "paso",    "fecha": "...", "carril": 1, "esperaSeg": 23.5, "enCola": 4 },
//     { "tipo": "fase",    "fase": "EsteOeste", "modo": "adaptativo" },
//     { "tipo": "boton_peatonal" },
//     { "tipo": "lectura", "carril": 3, "enCola": 6, "densidad": 35, "vehiculos": 4, "esperaSeg": 40 }
//   ]
// }
public class EventoTelemetriaDto
{
    public string Tipo { get; set; } = string.Empty;   // llegada | paso | fase | boton_peatonal | cambio_modo | lectura | comando_confirmado
    public DateTime? Fecha { get; set; }               // UTC; si no viene se usa la hora de recepción
    public int? Carril { get; set; }                   // 1 Norte, 2 Sur, 3 Este, 4 Oeste
    public string? NombreCarril { get; set; }          // alternativa a "carril": "Norte"
    public string? Modo { get; set; }                  // fijo | adaptativo
    public string? Fase { get; set; }                  // NorteSur | EsteOeste
    public int? EnCola { get; set; }
    public decimal? EsperaSeg { get; set; }
    public int? Densidad { get; set; }
    public int? Vehiculos { get; set; }
    public int? ComandoId { get; set; }
}

public class MensajeTelemetria
{
    public string? DeviceId { get; set; }
    public List<EventoTelemetriaDto> Eventos { get; set; } = new();
}

public class ResultadoTelemetria
{
    public int EventosProcesados { get; set; }
    public int EventosIgnorados { get; set; }
    public bool PlanEnviado { get; set; }
    public List<int> AlertasCreadas { get; set; } = new();
}

// ---- Formato anterior (POST /Telemetria/lecturas). Se sigue aceptando. ----
public class LecturaCarrilDto
{
    public string Carril { get; set; } = string.Empty;      // Norte | Sur | Este | Oeste
    public int VehiculosEnCola { get; set; }
    public int VehiculosPasaron { get; set; }
    public int EsperaSegundos { get; set; }
    public int Densidad { get; set; }
}

public class LecturasCruceDto
{
    public string? DeviceId { get; set; }
    public List<LecturaCarrilDto> Carriles { get; set; } = new();
}
