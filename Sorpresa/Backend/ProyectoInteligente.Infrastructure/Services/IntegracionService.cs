using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Domain.Entities;
using ProyectoInteligente.Infrastructure.Hubs;

namespace ProyectoInteligente.Infrastructure.Services;

// singleton, so the scoped occupancy service is created per call through a scope
public class IntegracionService(IServiceScopeFactory scopes, IHubContext<ClinicHub> hub, ILogger<IntegracionService> logger) : IIntegracionService
{
    public async Task GuardarEnDbSqlAsync(ResumenDeteccion datos, CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IOcupacionService>().RegistrarAsync(datos.Personas, null, ct);
        logger.LogInformation("Ocupacion guardada: {Personas} personas", datos.Personas);
    }

    // the admin screen shows the GPT summary as soon as it is ready
    public void EnviarAAppMovil(ResumenDeteccion datos) =>
        _ = hub.Clients.Group("admin").SendAsync("resumen", new { datos.Personas, datos.Hora, datos.Resumen });
}
