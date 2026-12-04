using AlmacenInteligente.Application.Common;
using AlmacenInteligente.Application.DTOs;
using AlmacenInteligente.Application.Interfaces;
using AlmacenInteligente.Domain.Constantes;

namespace AlmacenInteligente.Application.Services;

// Estado para el LED y el buzzer de la Raspberry: un renglón por cada espacio cuyo producto tiene una alerta ACTIVA.
// La maqueta tiene una sola Raspberry, así que todos los espacios son suyos; dispositivoId se valida y se registra.
public class EstadoDispositivoService(IAlertaRepository alertas, IEspacioRepository espacios) : IEstadoDispositivoService
{
    private const int MaximoAlertas = 200;

    public async Task<Resultado<EstadoDispositivoDto>> ObtenerAsync(string? dispositivoId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dispositivoId))
            return Resultado<EstadoDispositivoDto>.Falla(TipoError.Validacion, "Falta el dispositivoId.");

        var activas = await alertas.ListarAsync(EstadosAlerta.Activa, MaximoAlertas, ct);
        var todos = await espacios.ListarAsync(null, ct);

        var lista = activas
            .SelectMany(a => todos
                .Where(e => e.ProductoId == a.ProductoId)
                .Select(e => new AlertaEspacioDto(e.Id, a.ProductoId, DateTime.SpecifyKind(a.CreadaEn, DateTimeKind.Utc))))
            .OrderBy(x => x.EspacioId)
            .ToList();

        return Resultado<EstadoDispositivoDto>.Exito(new EstadoDispositivoDto(lista, DateTime.UtcNow));
    }
}
