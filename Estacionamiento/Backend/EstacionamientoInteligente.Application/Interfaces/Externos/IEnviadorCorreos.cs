namespace EstacionamientoInteligente.Application.Interfaces.Externos;

/// <summary>Un correo listo para mandar: versión HTML y versión de texto plano.</summary>
public sealed record CorreoSaliente(string Para, string Asunto, string Html, string Texto);

/// <summary>
/// Correos a los usuarios: bienvenida, aviso de inicio de sesión y recuperación de contraseña.
/// Lo implementa Infrastructure con Azure Communication Services (Email).
/// </summary>
public interface IEnviadorCorreos
{
    /// <summary>
    /// Deja el correo en una cola y regresa de inmediato: se manda en segundo plano para no hacer
    /// lento el login. Si el envío falla solo se registra en el log; nunca rompe la petición.
    /// </summary>
    void Encolar(CorreoSaliente correo);
}
