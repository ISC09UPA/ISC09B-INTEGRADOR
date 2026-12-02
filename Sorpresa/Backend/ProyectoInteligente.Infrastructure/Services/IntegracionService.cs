using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProyectoInteligente.Application.Common.Interfaces;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Domain.Entities;
using ProyectoInteligente.Domain.Enums;
using ProyectoInteligente.Infrastructure.Hubs;

namespace ProyectoInteligente.Infrastructure.Services;

// singleton, so the scoped DbContext is created per call through a scope
public class IntegracionService(IServiceScopeFactory scopes, IHubContext<ClinicHub> hub, ILogger<IntegracionService> logger) : IIntegracionService
{
    public async Task GuardarEnDbSqlAsync(ResumenDeteccion datos, CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

        db.OcupacionesSala.Add(new OcupacionSala { Personas = datos.Personas });

        var valor = await db.Configuraciones.Where(c => c.Clave == "capacidad_sala").Select(c => c.Valor).FirstOrDefaultAsync(ct);
        if (int.TryParse(valor, out var capacidad) && datos.Personas >= capacidad
            && !await db.Alertas.AnyAsync(a => a.Tipo == TipoAlerta.SalaLlena && !a.Leida, ct))
            db.Alertas.Add(new Alerta { Tipo = TipoAlerta.SalaLlena, Mensaje = $"Sala llena: {datos.Personas} personas (capacidad {capacidad})" });

        await db.SaveChangesAsync(ct);
        await hub.Ocupacion(datos.Personas, capacidad);
        logger.LogInformation("Ocupacion guardada: {Personas} personas", datos.Personas);
    }

    // the admin screen shows the GPT summary as soon as it is ready
    public void EnviarAAppMovil(ResumenDeteccion datos) =>
        _ = hub.Clients.Group("admin").SendAsync("resumen", new { datos.Personas, datos.Hora, datos.Resumen });
}
