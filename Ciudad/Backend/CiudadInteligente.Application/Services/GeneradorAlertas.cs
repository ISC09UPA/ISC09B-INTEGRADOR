using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Application.Services;

// Cualquier microservicio que detecte algo (telemetría, cruce, reportes) crea la alerta aquí:
// 1) se guarda en la tabla Alertas (la app la ve aunque el microservicio de alertas esté caído)
// 2) se publica en la cola "alertas" para que el microservicio de alertas mande la notificación push
public class GeneradorAlertas
{
    private readonly IAlertaRepository _alertas;
    private readonly IUnidadDeTrabajo _uow;
    private readonly IPublicadorEventos _publicador;
    private readonly IReloj _reloj;

    public GeneradorAlertas(IAlertaRepository alertas, IUnidadDeTrabajo uow, IPublicadorEventos publicador, IReloj reloj)
    {
        _alertas = alertas;
        _uow = uow;
        _publicador = publicador;
        _reloj = reloj;
    }

    public async Task<Alerta> CrearAsync(TipoAlerta tipo, SeveridadAlerta severidad, string titulo, string detalle,
        byte? carril = null, bool notificar = true, CancellationToken ct = default)
    {
        var alerta = new Alerta
        {
            Tipo = tipo,
            Severidad = severidad,
            Titulo = Recortar(titulo, 120),
            Detalle = Recortar(detalle, 300),
            Carril = carril,
            Fecha = _reloj.AhoraUtc,
            Atendida = false,
            Notificada = !notificar
        };
        _alertas.Agregar(alerta);
        await _uow.GuardarCambiosAsync(ct);

        if (notificar)
        {
            try
            {
                await _publicador.PublicarAlertaAsync(alerta.Id, ct);
            }
            catch
            {
                // Si la cola no está disponible la alerta ya quedó guardada; solo falta la notificación.
            }
        }
        return alerta;
    }

    private static string Recortar(string texto, int max) =>
        texto.Length <= max ? texto : texto[..max];
}
