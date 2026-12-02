namespace ProyectoInteligente.Application.Interfaces;

public interface IEmailService
{
    Task<bool> SendAsync(string to, string subject, string html, CancellationToken ct = default);
}
