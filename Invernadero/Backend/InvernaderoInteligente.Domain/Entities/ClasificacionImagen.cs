namespace InvernaderoInteligente.Domain.Entities;

public class ClasificacionImagen
{
    public int id_Clasificacion { get; set; }
    public string blobName { get; set; } = string.Empty;
    public string? topTag { get; set; }
    public double topProbability { get; set; }
    public DateTime fecha_Clasificacion { get; set; }
}
