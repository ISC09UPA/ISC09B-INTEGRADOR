namespace ProyectoInteligente.Infrastructure.Options;

public class AzureBlobOptions
{
    public string ConnectionString { get; set; } = string.Empty;
    public string Container { get; set; } = "salas";
}
