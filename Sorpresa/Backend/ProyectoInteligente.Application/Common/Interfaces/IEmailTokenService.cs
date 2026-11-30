namespace ProyectoInteligente.Application.Common.Interfaces;

public interface IEmailTokenService
{
    string Create(int userId);

    bool TryValidate(string? token, out int userId);
}
