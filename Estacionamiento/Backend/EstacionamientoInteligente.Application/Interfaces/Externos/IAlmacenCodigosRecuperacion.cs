namespace EstacionamientoInteligente.Application.Interfaces.Externos;

/// <summary>Código de "¿Olvidaste tu contraseña?". Solo se guarda su hash, nunca el código.</summary>
public sealed record CodigoRecuperacion(string Hash, DateTime Creado, DateTime Expira, int Intentos);

/// <summary>
/// Códigos de recuperación pendientes, uno por correo. Viven en memoria (duran 15 minutos),
/// así que no hace falta tocar las tablas de la base. Si la API se reinicia, se pierden y hay que pedir otro.
/// </summary>
public interface IAlmacenCodigosRecuperacion
{
    CodigoRecuperacion? Obtener(string correo);

    void Guardar(string correo, CodigoRecuperacion codigo);

    void Quitar(string correo);
}
