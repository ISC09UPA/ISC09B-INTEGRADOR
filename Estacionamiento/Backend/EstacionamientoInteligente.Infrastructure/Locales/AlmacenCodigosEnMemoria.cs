using System.Collections.Concurrent;
using EstacionamientoInteligente.Application.Interfaces.Externos;

namespace EstacionamientoInteligente.Infrastructure.Locales;

/// <summary>Códigos de recuperación en memoria: duran 15 minutos y se pierden si la API se reinicia.</summary>
public class AlmacenCodigosEnMemoria : IAlmacenCodigosRecuperacion
{
    private readonly ConcurrentDictionary<string, CodigoRecuperacion> codigos = new();

    public CodigoRecuperacion? Obtener(string correo) => codigos.GetValueOrDefault(correo);

    public void Guardar(string correo, CodigoRecuperacion codigo) => codigos[correo] = codigo;

    public void Quitar(string correo) => codigos.TryRemove(correo, out _);
}
