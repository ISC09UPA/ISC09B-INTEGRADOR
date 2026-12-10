using AlimentadorInteligente.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AlimentadorInteligente.Infrastructure.Mensajeria;

/// <summary>
/// Respaldo sin Service Bus: despacha la alerta en el mismo proceso, en su propio scope, para que
/// desarrollo y pruebas funcionen sin la cola configurada.
/// </summary>
public class ColaAlertasEnProceso(IServiceScopeFactory scopes, ILogger<ColaAlertasEnProceso> logger) : IColaAlertas
{
    public Task PublicarAsync(int alertaId, CancellationToken ct = default) => DespacharAsync(alertaId, ct);

    public async Task DespacharAsync(int alertaId, CancellationToken ct = default)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IDespachadorAlertas>().DespacharAsync(alertaId, ct);
        }
        catch (Exception ex)
        {
            // Igual que con la cola: una falla al notificar no puede tumbar la operación que creó la alerta
            logger.LogWarning(ex, "No se pudo notificar la alerta {AlertaId} en proceso", alertaId);
        }
    }
}
