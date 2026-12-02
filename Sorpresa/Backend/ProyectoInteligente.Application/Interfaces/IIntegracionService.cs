using ProyectoInteligente.Domain.Entities;

namespace ProyectoInteligente.Application.Interfaces;

public interface IIntegracionService
{
    Task GuardarEnDbSqlAsync(ResumenDeteccion datos, CancellationToken ct = default);
    void EnviarAAppMovil(ResumenDeteccion datos);
}
