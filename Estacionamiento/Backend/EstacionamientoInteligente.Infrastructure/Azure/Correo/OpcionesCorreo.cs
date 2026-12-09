namespace EstacionamientoInteligente.Infrastructure.Azure.Correo;

/// <summary>
/// Azure Communication Services (Email). Va en user-secrets:
/// <c>Azure:Email:ConnectionString</c> (Communication Services → Claves) y
/// <c>Azure:Email:Remitente</c> (por ejemplo DoNotReply@xxxx.azurecomm.net, del dominio conectado).
/// </summary>
public sealed class OpcionesCorreo
{
    public const string Seccion = "Azure:Email";

    public string? ConnectionString { get; set; }

    public string? Remitente { get; set; }
}
