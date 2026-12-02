using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProyectoInteligente.Application.Common.Interfaces;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Domain.Entities;
using ProyectoInteligente.Domain.Enums;

namespace ProyectoInteligente.Infrastructure.Services;

// singleton, so the scoped DbContext is created per call through a scope
public class IntegracionService(IServiceScopeFactory scopes, ILogger<IntegracionService> logger) : IIntegracionService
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
        logger.LogInformation("Ocupacion guardada: {Personas} personas", datos.Personas);
    }

    // the mobile app polls the API, so there is nothing to push
    public void EnviarAAppMovil(ResumenDeteccion datos) =>
        logger.LogInformation("Resumen listo para la app: {Resumen}", datos.Resumen);
}
