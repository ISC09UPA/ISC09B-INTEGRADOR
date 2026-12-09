using EstacionamientoInteligente.Application.Interfaces.Externos;
using EstacionamientoInteligente.Infrastructure.Azure.Correo;
using Microsoft.Extensions.Logging;

namespace EstacionamientoInteligente.Infrastructure.Locales;

/// <summary>
/// Sin la llave de Azure Communication Services el correo no se manda: se escribe en la consola de la API,
/// para poder probar (por ejemplo, ver el código de recuperación) sin la nube.
/// </summary>
public class TransporteCorreoLocal(ILogger<TransporteCorreoLocal> logger) : ITransporteCorreo
{
    public Task EnviarAsync(CorreoSaliente correo, CancellationToken cancelacion)
    {
        logger.LogInformation(
            "Correo SIN ENVIAR (falta Azure:Email) para {Para} · {Asunto}\n{Texto}",
            correo.Para, correo.Asunto, correo.Texto);
        return Task.CompletedTask;
    }
}
