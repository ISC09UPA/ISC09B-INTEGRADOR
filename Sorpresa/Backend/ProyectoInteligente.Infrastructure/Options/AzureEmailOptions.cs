namespace ProyectoInteligente.Infrastructure.Options;

public class AzureEmailOptions
{
    public string ConnectionString { get; set; } = string.Empty;
    public string SenderAddress { get; set; } = string.Empty;
}
