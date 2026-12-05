using Azure;
using Azure.Communication.Email;
using InvernaderoInteligente.Application.DTOs.Emails;
using InvernaderoInteligente.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace InvernaderoInteligente.Infrastructure.ExternalServices;

public sealed class EmailService : IEmailService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<EmailService> _logger;

    public EmailService(IConfiguration configuration, ILogger<EmailService> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task EnviarCorreoAsync(
        EnviarCorreoDto request,
        CancellationToken cancellationToken = default)
    {
        var connectionString = _configuration["AzureCommunicationServices:ConnectionString"];
        var senderAddress = _configuration["AzureCommunicationServices:SenderAddress"];

        if (!string.IsNullOrWhiteSpace(connectionString) && !string.IsNullOrWhiteSpace(senderAddress))
        {
            await EnviarConAzureAsync(connectionString, senderAddress, request, cancellationToken);
            return;
        }

        // Entorno local/sin Azure: se guarda el correo en una bandeja de salida
        // local para poder verificar que el registro "envía" el correo de bienvenida.
        await GuardarEnOutboxLocalAsync(request, cancellationToken);
    }

    private async Task EnviarConAzureAsync(
        string connectionString,
        string senderAddress,
        EnviarCorreoDto request,
        CancellationToken cancellationToken)
    {
        var emailClient = new EmailClient(connectionString);
        var emailMessage = new EmailMessage(
            senderAddress: senderAddress,
            recipientAddress: request.Destinatario,
            content: new EmailContent(request.Asunto)
            {
                PlainText = request.Mensaje
            });

        var operation = await emailClient.SendAsync(
            WaitUntil.Completed,
            emailMessage,
            cancellationToken);

        if (operation.Value.Status != EmailSendStatus.Succeeded)
        {
            throw new InvalidOperationException(
                $"No se pudo enviar el correo a {request.Destinatario}. Estado: {operation.Value.Status}");
        }
    }

    private async Task GuardarEnOutboxLocalAsync(
        EnviarCorreoDto request,
        CancellationToken cancellationToken)
    {
        var carpeta = _configuration["Email:OutboxPath"];
        if (string.IsNullOrWhiteSpace(carpeta))
        {
            carpeta = Path.Combine(AppContext.BaseDirectory, "outbox");
        }

        Directory.CreateDirectory(carpeta);

        var nombre = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}.eml";
        var ruta = Path.Combine(carpeta, nombre);

        var contenido =
            $"To: {request.Destinatario}{Environment.NewLine}" +
            $"Subject: {request.Asunto}{Environment.NewLine}" +
            $"{Environment.NewLine}" +
            request.Mensaje;

        await File.WriteAllTextAsync(ruta, contenido, cancellationToken);
        _logger.LogInformation("Correo local guardado en {Ruta} (destinatario: {Destinatario}).", ruta, request.Destinatario);
    }
}
