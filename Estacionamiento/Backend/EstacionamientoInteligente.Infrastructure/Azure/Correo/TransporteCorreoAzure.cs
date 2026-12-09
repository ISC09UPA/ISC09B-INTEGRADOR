using Azure;
using Azure.Communication.Email;
using EstacionamientoInteligente.Application.Interfaces.Externos;
using Microsoft.Extensions.Options;

namespace EstacionamientoInteligente.Infrastructure.Azure.Correo;

/// <summary>Manda el correo con Azure Communication Services (Email).</summary>
public class TransporteCorreoAzure(IOptions<OpcionesCorreo> opciones) : ITransporteCorreo
{
    private readonly EmailClient cliente = new(opciones.Value.ConnectionString);

    private readonly string remitente = !string.IsNullOrWhiteSpace(opciones.Value.Remitente)
        ? opciones.Value.Remitente
        : throw new InvalidOperationException(
            "Falta Azure:Email:Remitente (por ejemplo DoNotReply@xxxx.azurecomm.net) en user-secrets.");

    public async Task EnviarAsync(CorreoSaliente correo, CancellationToken cancelacion) =>
        // WaitUntil.Started: regresa cuando Azure acepta el correo, sin esperar a que se entregue.
        await cliente.SendAsync(
            WaitUntil.Started, remitente, correo.Para, correo.Asunto, correo.Html, correo.Texto, cancelacion);
}
