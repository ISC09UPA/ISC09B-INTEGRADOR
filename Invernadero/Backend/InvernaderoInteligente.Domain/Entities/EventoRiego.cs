namespace InvernaderoInteligente.Domain.Entities;

public class EventoRiego
{
    public int id_Evento { get; set; }
    public string tipo { get; set; } = "Manual"; // Manual | Automatico
    public int duracionSeg { get; set; }
    public double litros { get; set; }
    public DateTime fecha { get; set; }
}
