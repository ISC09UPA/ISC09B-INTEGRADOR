using AlimentadorInteligente.Application.Abstractions;
using AlimentadorInteligente.Infrastructure.Options;
using Azure;
using Azure.Communication.Email;
using Azure.Identity;
using Microsoft.Extensions.Logging;

namespace AlimentadorInteligente.Infrastructure.Notifications;

/// <summary>
/// Envía los correos de alertas con Azure Communication Services. Igual que <see cref="ExpoPushService"/>,
/// una falla de correo nunca tira la operación que generó la alerta.
/// </summary>
public class AzureEmailService(EmailOptions opciones, ILogger<AzureEmailService> logger) : IEmailService
{
    private readonly EmailClient? _cliente = CrearCliente(opciones);
    private bool _avisoDeFaltaDeConfiguracion;

    public async Task EnviarAsync(string destinatario, string asunto, string html, string textoPlano, CancellationToken ct = default)
    {
        // Sin recurso o sin remitente el correo queda deshabilitado: se avisa una sola vez y se sigue.
        if (_cliente is null || string.IsNullOrWhiteSpace(opciones.Remitente))
        {
            if (!_avisoDeFaltaDeConfiguracion)
            {
                _avisoDeFaltaDeConfiguracion = true;
                logger.LogInformation(
                    "El correo de alertas no está configurado (Email:ConnectionString o Email:Endpoint y Email:Remitente); no se enviarán correos.");
            }
            return;
        }

        var contenido = new EmailContent(asunto) { Html = html, PlainText = textoPlano };
        var mensaje = new EmailMessage(
            opciones.Remitente, new EmailRecipients([new EmailAddress(destinatario)]), contenido);

        try
        {
            // No se espera la entrega: la alerta no puede quedarse colgada esperando al servicio de correo
            await _cliente.SendAsync(WaitUntil.Started, mensaje, ct);
        }
        catch (RequestFailedException ex)
        {
            logger.LogWarning(ex, "El correo a {Destinatario} falló ({Codigo})", destinatario, ex.ErrorCode);
        }
        catch (Exception ex)
        {
            // Cualquier falla de red o del SDK: se registra y se sigue
            logger.LogWarning(ex, "No se pudo enviar el correo a {Destinatario}", destinatario);
        }
    }

    /// <summary>Cadena de conexión (desarrollo) → endpoint con identidad administrada (Azure) → sin cliente.</summary>
    private static EmailClient? CrearCliente(EmailOptions opciones)
    {
        if (!string.IsNullOrWhiteSpace(opciones.ConnectionString))
            return new EmailClient(opciones.ConnectionString);
        if (!string.IsNullOrWhiteSpace(opciones.Endpoint))
            return new EmailClient(new Uri(opciones.Endpoint), new DefaultAzureCredential());
        return null;
    }
}
