namespace ProyectoInteligente.Infrastructure.Options;

public class AzureServiceBusOptions
{
    public string ConnectionString { get; set; } = string.Empty;
    public string Queue { get; set; } = "eventos";
}
