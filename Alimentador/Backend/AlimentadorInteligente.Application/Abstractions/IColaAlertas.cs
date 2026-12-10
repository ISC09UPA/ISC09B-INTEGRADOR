namespace AlimentadorInteligente.Application.Abstractions;

/// <summary>
/// Cola de alertas pendientes de notificar. AlertaService solo publica el id para que el push y el correo
/// salgan fuera de la petición (Azure Service Bus); en desarrollo se despachan en el mismo proceso.
/// </summary>
public interface IColaAlertas
{
    Task PublicarAsync(int alertaId, CancellationToken ct = default);
}

/// <summary>
/// Envía el push y los correos de una alerta ya guardada. Es idempotente: si
/// <see cref="Domain.Entities.Alerta.NotificadaEn"/> tiene valor, no vuelve a notificar.
/// </summary>
public interface IDespachadorAlertas
{
    Task DespacharAsync(int alertaId, CancellationToken ct = default);
}
