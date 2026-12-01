namespace InvernaderoInteligente.Domain.Entities;

public class PrediccionRiegoRegistro
{
    public int id_Prediccion { get; set; }
    public string dispositivo { get; set; } = string.Empty;
    public string maceta { get; set; } = string.Empty;
    public string regar { get; set; } = string.Empty; // "SI" | "NO"
    public DateTime fecha_Prediccion { get; set; }
}
