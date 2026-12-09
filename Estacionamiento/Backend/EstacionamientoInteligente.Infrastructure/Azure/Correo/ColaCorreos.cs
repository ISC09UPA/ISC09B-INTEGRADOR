using System.Threading.Channels;
using EstacionamientoInteligente.Application.Interfaces.Externos;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EstacionamientoInteligente.Infrastructure.Azure.Correo;

/// <summary>
/// Cola de correos en memoria: los services encolan y este proceso en segundo plano los manda uno por uno.
/// Así el login no espera a Azure, y si un envío falla solo se registra en el log.
/// </summary>
public class ColaCorreos(ITransporteCorreo transporte, ILogger<ColaCorreos> logger)
    : BackgroundService, IEnviadorCorreos
{
    // Si se juntan más de 100 (Azure caído mucho tiempo), se descartan los más viejos.
    private readonly Channel<CorreoSaliente> cola = Channel.CreateBounded<CorreoSaliente>(
        new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public void Encolar(CorreoSaliente correo)
    {
        if (!cola.Writer.TryWrite(correo))
            logger.LogWarning("No se pudo encolar el correo \"{Asunto}\".", correo.Asunto);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var correo in cola.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await transporte.EnviarAsync(correo, stoppingToken);
                logger.LogInformation("Correo \"{Asunto}\" enviado a {Para}.", correo.Asunto, correo.Para);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "No se pudo enviar el correo \"{Asunto}\" a {Para}.", correo.Asunto, correo.Para);
            }
        }
    }
}
