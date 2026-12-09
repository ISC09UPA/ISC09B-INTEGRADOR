namespace CiudadInteligente.Web;

// Qué endpoints expone cada microservicio
[Flags]
public enum ModuloServicio
{
    Usuarios = 1,      // Auth, Cruce (estado y control), Dispositivos (comandos, cámara), Estadísticas
    Alertas = 2,       // Alertas, Reportes/Incidentes (fotos + Computer Vision), Notificaciones
    Telemetria = 4,    // Entrada HTTP de telemetría (respaldo de IoT Hub): encola en "telemetria"
    Todos = Usuarios | Alertas | Telemetria
}
