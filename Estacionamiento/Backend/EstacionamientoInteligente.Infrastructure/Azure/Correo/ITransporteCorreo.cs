using EstacionamientoInteligente.Application.Interfaces.Externos;

namespace EstacionamientoInteligente.Infrastructure.Azure.Correo;

/// <summary>Quién manda de verdad el correo: Azure Communication Services o, sin llave, el log.</summary>
public interface ITransporteCorreo
{
    Task EnviarAsync(CorreoSaliente correo, CancellationToken cancelacion);
}
