using CiudadInteligente.Domain.Logica;

namespace CiudadInteligente.Application;

// Parámetros de negocio. Se leen de la sección "Ciudad" de appsettings.json
// (o de variables de entorno Ciudad__ZonaHoraria, Ciudad__CapacidadVehiculosHora, ...).
public class OpcionesCiudad
{
    // Azure App Service corre en UTC; las horas que ve el usuario se convierten a esta zona
    public string ZonaHoraria { get; set; } = "America/Mexico_City";

    // Vehículos por hora (todos los carriles) que consideramos 100 % de congestión
    public int CapacidadVehiculosHora { get; set; } = 120;

    // Si no llega telemetría en este tiempo, la Raspberry se considera fuera de línea
    public int SegundosDispositivoEnLinea { get; set; } = 60;

    // Índice de congestión (fusión) a partir del cual se genera alerta
    public int UmbralAlertaCongestion { get; set; } = 80;
    public int MinutosEntreAlertasCongestion { get; set; } = 10;

    // Eventos más viejos que esto (sincronizados tras estar offline) solo van al histórico,
    // no cambian el estado actual del cruce
    public int SegundosEventoVigente { get; set; } = 120;

    // Mínimo de segundos entre planes adaptativos enviados a la Raspberry.
    // Cada plan es un mensaje de IoT Hub (el nivel gratis F1 permite 8,000 al día).
    public int SegundosEntrePlanes { get; set; } = 30;

    // Carriles que existen físicamente en la maqueta (1 Norte, 2 Sur, 3 Este, 4 Oeste).
    // La maqueta del proyecto tiene 2 calles de un sentido: Norte (calle 1) y Este (calle 2) => "1,3".
    // Variable de entorno: Ciudad__CarrilesActivos=1,3   (vacío = los 4)
    public string CarrilesActivos { get; set; } = "1,2,3,4";

    public HashSet<byte> NumerosCarrilesActivos()
    {
        var numeros = (CarrilesActivos ?? string.Empty)
            .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(t => byte.TryParse(t.Trim(), out var n) ? n : (byte)0)
            .Where(n => n is >= 1 and <= 4)
            .ToHashSet();
        return numeros.Count == 0 ? new HashSet<byte> { 1, 2, 3, 4 } : numeros;
    }

    public ParametrosSemaforo Semaforo { get; set; } = new();
}
