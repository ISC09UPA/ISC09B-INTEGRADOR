namespace ProyectoInteligente.Application.Interfaces;

public interface IEventPublisher
{
    Task PublishAsync(string tipo, object datos, CancellationToken ct = default);
}
