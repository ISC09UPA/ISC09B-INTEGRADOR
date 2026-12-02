using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using ProyectoInteligente.Application.Common.Interfaces;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Domain.Entities;
using ProyectoInteligente.Domain.Enums;
using ProyectoInteligente.Infrastructure.Hubs;

namespace ProyectoInteligente.Infrastructure.Services;

public class OcupacionService(IAppDbContext db, IHubContext<ClinicHub> hub, IEventPublisher events) : IOcupacionService
{
    public async Task RegistrarAsync(int personas, string? fotoUrl, CancellationToken ct = default)
    {
        db.OcupacionesSala.Add(new OcupacionSala { Personas = personas, FotoUrl = fotoUrl });

        var valor = await db.Configuraciones.Where(c => c.Clave == "capacidad_sala").Select(c => c.Valor).FirstOrDefaultAsync(ct);
        int.TryParse(valor, out var capacidad);

        // only one unread "room full" alert at a time, so the event is published once per episode
        var alertaNueva = capacidad > 0 && personas >= capacidad
            && !await db.Alertas.AnyAsync(a => a.Tipo == TipoAlerta.SalaLlena && !a.Leida, ct);
        if (alertaNueva)
            db.Alertas.Add(new Alerta { Tipo = TipoAlerta.SalaLlena, Mensaje = $"Sala llena: {personas} personas (capacidad {capacidad})" });

        await db.SaveChangesAsync(ct);
        await hub.Ocupacion(personas, capacidad);
        if (alertaNueva) await events.PublishAsync("sala_llena", new { personas, capacidad }, ct);
    }
}
