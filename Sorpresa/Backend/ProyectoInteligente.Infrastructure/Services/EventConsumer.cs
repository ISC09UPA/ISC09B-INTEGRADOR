using System.Net;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Infrastructure.Options;

namespace ProyectoInteligente.Infrastructure.Services;

// reads the queue in the background; a bad connection string only logs, it never stops the API
public class EventConsumer(AzureServiceBusOptions options, IEmailService email, IConfiguration config, ILogger<EventConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(options.ConnectionString)) return;
        try
        {
            await using var client = new ServiceBusClient(options.ConnectionString);
            await using var processor = client.CreateProcessor(options.Queue, new ServiceBusProcessorOptions { MaxConcurrentCalls = 1 });

            processor.ProcessMessageAsync += async args =>
            {
                var json = args.Message.Body.ToString();
                logger.LogInformation("Evento recibido ({Tipo}): {Evento}", args.Message.Subject, json);

                if (args.Message.Subject == "sala_llena" && config["Alertas:Correo"] is { Length: > 0 } destino)
                    await email.SendAsync(destino, "Sala de espera llena",
                        $"<p>Se detecto la sala de espera llena.</p><pre>{WebUtility.HtmlEncode(json)}</pre>", args.CancellationToken);
            };
            processor.ProcessErrorAsync += args =>
            {
                logger.LogError(args.Exception, "Error en el consumidor de Service Bus");
                return Task.CompletedTask;
            };

            await processor.StartProcessingAsync(stoppingToken);
            try { await Task.Delay(Timeout.Infinite, stoppingToken); }
            catch (OperationCanceledException) { }
            await processor.StopProcessingAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "El consumidor de Service Bus no pudo iniciar");
        }
    }
}
