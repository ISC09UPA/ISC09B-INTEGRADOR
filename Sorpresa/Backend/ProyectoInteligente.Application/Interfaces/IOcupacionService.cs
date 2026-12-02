namespace ProyectoInteligente.Application.Interfaces;

public interface IOcupacionService
{
    Task RegistrarAsync(int personas, string? fotoUrl, CancellationToken ct = default);
}
