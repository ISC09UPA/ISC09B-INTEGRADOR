namespace CiudadInteligente.Application.DTOs;

public class AlertaDto
{
    public int Id { get; set; }
    public string Tipo { get; set; } = string.Empty;        // congestion | incidente | emergencia | camara | normal | dispositivo
    public string Titulo { get; set; } = string.Empty;
    public string Detalle { get; set; } = string.Empty;
    public string Hora { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
    public string Severidad { get; set; } = "blue";         // red | yellow | blue | green
    public int? Carril { get; set; }
    public bool Atendida { get; set; }
}

public class ResumenAlertasDto
{
    public int Pendientes { get; set; }
    public int? UltimaId { get; set; }
    public AlertaDto? Ultima { get; set; }
}

public class RegistroNotificacionDto
{
    public string Token { get; set; } = string.Empty;
    public string TipoToken { get; set; } = "fcm";          // fcm | apns | expo
    public string Plataforma { get; set; } = "android";
}
