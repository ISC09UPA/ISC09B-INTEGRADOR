namespace CiudadInteligente.Domain.Entities;

// Tabla DispositivosNotificacion: teléfonos registrados para recibir notificaciones push.
// En Azure el registro también se crea como "instalación" en Notification Hubs.
public class DispositivoNotificacion
{
    public int Id { get; set; }
    public int UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }
    public string Token { get; set; } = string.Empty;
    public string TipoToken { get; set; } = "fcm";      // fcm | apns | expo
    public string Plataforma { get; set; } = "android"; // android | ios | web
    public DateTime ActualizadoEn { get; set; } = DateTime.UtcNow;
}
