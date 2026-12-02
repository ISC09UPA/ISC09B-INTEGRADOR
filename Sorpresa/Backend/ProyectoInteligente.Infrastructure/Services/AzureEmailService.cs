using Azure;
using Azure.Communication.Email;
using Microsoft.Extensions.Logging;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Infrastructure.Options;

namespace ProyectoInteligente.Infrastructure.Services;

public class AzureEmailService : IEmailService
{
    private readonly EmailClient? _client;
    private readonly string _sender;
    private readonly ILogger<AzureEmailService> _logger;

    public AzureEmailService(AzureEmailOptions options, ILogger<AzureEmailService> logger)
    {
        _logger = logger;
        _sender = options.SenderAddress;
        if (string.IsNullOrWhiteSpace(options.ConnectionString) || string.IsNullOrWhiteSpace(options.SenderAddress))
        {
            _logger.LogWarning("AzureEmail no esta configurado: los correos no se enviaran (el contenido se escribe en el log).");
            return;
        }
        _client = new EmailClient(options.ConnectionString);
    }

    public async Task<bool> SendAsync(string to, string subject, string html, CancellationToken ct = default)
    {
        if (_client == null)
        {
            _logger.LogWarning("Correo NO enviado a {To} ({Subject}). Contenido: {Html}", to, subject, html);
            return false;
        }
        try
        {
            await _client.SendAsync(WaitUntil.Started, _sender, to, subject, html, cancellationToken: ct);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo enviar el correo a {To}", to);
            return false;
        }
    }
}
