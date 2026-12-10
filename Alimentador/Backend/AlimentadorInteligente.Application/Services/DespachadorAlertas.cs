using System.Net;
using AlimentadorInteligente.Application.Abstractions;
using AlimentadorInteligente.Domain.Entities;
using AlimentadorInteligente.Domain.Enums;
using AlimentadorInteligente.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace AlimentadorInteligente.Application.Services;

/// <summary>
/// Manda el push y los correos de una alerta. Vive aparte de <see cref="AlertaService"/> porque lo ejecuta
/// el consumidor de la cola, no la petición que creó la alerta: así una caída de Expo o del correo no
/// retrasa al dispositivo y Service Bus puede reintentar.
/// </summary>
public class DespachadorAlertas(
    IAppDbContext db, IPushService push, IEmailService email, NotificacionEmailOpciones emailOpciones,
    TimeProvider reloj) : IDespachadorAlertas
{
    public async Task DespacharAsync(int alertaId, CancellationToken ct = default)
    {
        var alerta = await db.Alertas.Include(a => a.Alimentador).FirstOrDefaultAsync(a => a.Id == alertaId, ct);
        // La alerta se pudo borrar, o el mensaje llegó repetido: no se notifica dos veces
        if (alerta is null || alerta.NotificadaEn is not null) return;

        var ahora = reloj.GetUtcNow();
        var tokens = await db.MiembrosAlimentador.AsNoTracking()
            .Where(m => m.AlimentadorId == alerta.AlimentadorId && m.Usuario.ExpoPushToken != null)
            .Select(m => m.Usuario.ExpoPushToken!)
            .ToListAsync(ct);

        // Las alertas que llegan atrasadas se marcan con la hora en que ocurrieron (sección 8.3)
        var cuerpo = alerta.Mensaje;
        if (ahora - alerta.OcurridaEn > TimeSpan.FromMinutes(5))
            cuerpo = $"{alerta.Mensaje} (ocurrió a las {CalendarioLocal.Hora(alerta.OcurridaEn, alerta.Alimentador.ZonaHoraria)})";

        await push.EnviarAsync(tokens, TituloDe(alerta.Tipo), cuerpo, ct);

        if (emailOpciones.EsImportante(alerta.Tipo))
            await EnviarCorreosAsync(alerta, cuerpo, ct);

        alerta.NotificadaEn = ahora;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Un correo por destinatario (nunca en copia, para no exponer las direcciones entre miembros del
    /// alimentador). Solo a miembros activos que quieran recibir alertas por correo.
    /// </summary>
    private async Task EnviarCorreosAsync(Alerta alerta, string cuerpo, CancellationToken ct)
    {
        var destinatarios = await db.MiembrosAlimentador.AsNoTracking()
            .Where(m => m.AlimentadorId == alerta.AlimentadorId && m.Usuario.Activo && m.Usuario.RecibirAlertasEmail)
            .Select(m => new { m.Usuario.Nombre, m.Usuario.Email })
            .ToListAsync(ct);
        if (destinatarios.Count == 0) return;

        var titulo = TituloDe(alerta.Tipo);
        var asunto = $"Spencer · {titulo}";
        var hora = CalendarioLocal.Hora(alerta.OcurridaEn, alerta.Alimentador.ZonaHoraria);
        var tituloHtml = WebUtility.HtmlEncode(titulo);
        var cuerpoHtml = WebUtility.HtmlEncode(cuerpo);
        var alimentadorHtml = WebUtility.HtmlEncode(alerta.Alimentador.Nombre);

        foreach (var destinatario in destinatarios)
        {
            var nombreHtml = WebUtility.HtmlEncode(destinatario.Nombre);
            var html = $"""
                <div style="font-family:system-ui,-apple-system,'Segoe UI',Roboto,sans-serif;color:#1f2937;line-height:1.5;max-width:520px">
                  <p>Hola {nombreHtml}:</p>
                  <h2 style="font-size:18px;margin:0 0 8px">{tituloHtml}</h2>
                  <p style="margin:0 0 16px">{cuerpoHtml}</p>
                  <p style="margin:0;color:#6b7280;font-size:13px">{alimentadorHtml} · {hora} (hora local)</p>
                </div>
                """;
            var texto = $"""
                Hola {destinatario.Nombre}:

                {titulo}
                {cuerpo}

                {alerta.Alimentador.Nombre} · {hora} (hora local)
                """;
            await email.EnviarAsync(destinatario.Email, asunto, html, texto, ct);
        }
    }

    private static string TituloDe(TipoAlerta tipo) => tipo switch
    {
        TipoAlerta.NoHaComido => "Tu mascota no ha comido",
        TipoAlerta.BajaApetito => "Baja de apetito",
        TipoAlerta.Atasco => "Dispensador atascado",
        TipoAlerta.TolvaBaja => "Queda poco alimento",
        TipoAlerta.AlimentadorSinConexion => "Alimentador sin conexión",
        TipoAlerta.GatewaySinConexion => "Raspberry Pi sin conexión",
        TipoAlerta.ConexionRestablecida => "Conexión restablecida",
        _ => "Alimentador"
    };
}
