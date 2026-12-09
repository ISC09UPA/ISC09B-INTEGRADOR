using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CiudadInteligente.Web.Seguridad;

// Autenticación de la Raspberry en los endpoints HTTP (telemetría de respaldo, comandos, cámara).
// Encabezado:  X-Device-Key: <DEVICE_API_KEY>
// Por IoT Hub la Raspberry se autentica con su propia clave simétrica (o certificado X.509).
public class OpcionesDispositivo
{
    public const string ClaveDesarrollo = "dev-device-key-cambiar";
    public string? Clave { get; init; }

    public static OpcionesDispositivo Desde(IConfiguration c, bool esDesarrollo)
    {
        var clave = c["DEVICE_API_KEY"] ?? c["Dispositivos:Clave"];
        if (string.IsNullOrWhiteSpace(clave) && esDesarrollo) clave = ClaveDesarrollo;
        return new OpcionesDispositivo { Clave = string.IsNullOrWhiteSpace(clave) ? null : clave };
    }
}

public static class ClaveDispositivoExtensions
{
    public const string Encabezado = "X-Device-Key";

    public static TBuilder RequiereClaveDispositivo<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
    {
        builder.AddEndpointFilter(async (contexto, siguiente) =>
        {
            var http = contexto.HttpContext;
            var opciones = http.RequestServices.GetRequiredService<OpcionesDispositivo>();

            if (opciones.Clave is null)
            {
                http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Dispositivos")
                    .LogError("DEVICE_API_KEY no está configurada; se rechazan las peticiones de dispositivos");
                return Results.Json(new { mensaje = "Dispositivos deshabilitados en este servidor" }, statusCode: 503);
            }

            var recibida = http.Request.Headers[Encabezado].ToString();
            var ok = recibida.Length > 0 && CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(recibida), Encoding.UTF8.GetBytes(opciones.Clave));

            if (!ok) return Results.Json(new { mensaje = "Clave de dispositivo inválida" }, statusCode: 401);
            return await siguiente(contexto);
        });
        return builder;
    }
}
