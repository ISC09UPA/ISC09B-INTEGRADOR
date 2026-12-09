using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Domain.Entities;

// Tabla Cruces: estado más reciente del cruce. Sustituye a EstadoCruce del script original
// (que solo tenía columnas para 2 carriles); los carriles van en su propia tabla.
public class Cruce
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string DeviceId { get; set; } = "raspberry-cruce-01";   // dispositivo registrado en IoT Hub

    public ModoSemaforo Modo { get; set; } = ModoSemaforo.Adaptativo;
    public FaseSemaforo FaseActiva { get; set; } = FaseSemaforo.NorteSur;
    public bool Emergencia { get; set; }

    // Plan de tiempos de verde (segundos) que calcula el algoritmo adaptativo
    public int TiempoVerdeNorteSur { get; set; } = 30;
    public int TiempoVerdeEsteOeste { get; set; } = 30;
    public DateTime? PlanEnviadoEn { get; set; }      // último plan adaptativo enviado a la Raspberry

    // Botón peatonal de la maqueta
    public bool PeatonalSolicitado { get; set; }
    public DateTime? PeatonalSolicitadoEn { get; set; }

    // Último dato recibido de la Raspberry (sirve para saber si está en línea)
    public DateTime? UltimaTelemetria { get; set; }

    // Última captura de la cámara del cruce (referencia en Blob Storage o carpeta local)
    public string? UltimaCapturaRef { get; set; }
    public DateTime? UltimaCapturaEn { get; set; }

    public DateTime ActualizadoEn { get; set; } = DateTime.UtcNow;

    public List<Carril> Carriles { get; set; } = new();

    public int TiempoVerdeActual =>
        FaseActiva == FaseSemaforo.NorteSur ? TiempoVerdeNorteSur : TiempoVerdeEsteOeste;

    public Carril? CarrilPorNumero(int numero) => Carriles.FirstOrDefault(c => c.Numero == numero);

    public Carril? CarrilPorNombre(string nombre) =>
        Carriles.FirstOrDefault(c => c.Nombre.Equals(nombre, StringComparison.OrdinalIgnoreCase));

    // Cambia la fase y atiende la solicitud peatonal (los peatones cruzan en el cambio de fase)
    public void CambiarFase(FaseSemaforo fase, DateTime ahoraUtc)
    {
        if (FaseActiva != fase)
        {
            PeatonalSolicitado = false;
            PeatonalSolicitadoEn = null;
        }
        FaseActiva = fase;
        ActualizadoEn = ahoraUtc;
    }
}
