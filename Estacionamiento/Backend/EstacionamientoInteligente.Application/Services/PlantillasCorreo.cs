using System.Net;
using EstacionamientoInteligente.Application.Interfaces.Externos;
using EstacionamientoInteligente.Domain.Enums;

namespace EstacionamientoInteligente.Application.Services;

/// <summary>Texto de los correos que manda la API. Cada uno trae versión HTML y de texto plano.</summary>
public static class PlantillasCorreo
{
    private const string Sistema = "Estacionamiento Inteligente";

    public static CorreoSaliente Bienvenida(string nombre, string correo) =>
        Armar(
            correo,
            $"Bienvenido a {Sistema}",
            $"¡Hola, {nombre}!",
            [
                "Tu cuenta quedó creada.",
                "Desde la app puedes ver los lugares libres en tiempo real y tu historial de entradas y salidas.",
                "Para que tu auto aparezca en tu cuenta, pídele al administrador que registre tu placa con este mismo correo.",
            ]);

    public static CorreoSaliente InicioSesion(string nombre, string correo, RolUsuario rol, DateTime fechaUtc) =>
        Armar(
            correo,
            "Se inició sesión en tu cuenta",
            $"Hola, {nombre}",
            [
                $"Se inició sesión en tu cuenta de {Sistema} como {(rol == RolUsuario.Administrador ? "administrador" : "usuario")}.",
                $"Fecha: {HoraLocal(fechaUtc):dd/MM/yyyy} a las {HoraLocal(fechaUtc):HH:mm} (hora del centro de México).",
                "Si no fuiste tú, cambia tu contraseña desde \"¿Olvidaste tu contraseña?\" en la app.",
            ]);

    public static CorreoSaliente CodigoRecuperacion(string nombre, string correo, string codigo, int minutos) =>
        Armar(
            correo,
            $"Tu código para recuperar tu contraseña: {codigo}",
            $"Hola, {nombre}",
            [
                "Pediste recuperar tu contraseña. Escribe este código en la app:",
            ],
            codigo,
            [
                $"El código vence en {minutos} minutos.",
                "Si no lo pediste, ignora este correo: tu contraseña no cambia.",
            ]);

    public static CorreoSaliente ContrasenaCambiada(string nombre, string correo, DateTime fechaUtc) =>
        Armar(
            correo,
            "Tu contraseña cambió",
            $"Hola, {nombre}",
            [
                $"La contraseña de tu cuenta se cambió el {HoraLocal(fechaUtc):dd/MM/yyyy} a las {HoraLocal(fechaUtc):HH:mm}.",
                "Si no fuiste tú, avísale al administrador.",
            ]);

    /// <summary>Hora del centro de México para mostrar en los correos (la base guarda UTC).</summary>
    public static DateTime HoraLocal(DateTime fechaUtc)
    {
        try
        {
            var zona = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(fechaUtc, DateTimeKind.Utc), zona);
        }
        catch (TimeZoneNotFoundException)
        {
            return fechaUtc.AddHours(-6); // México ya no tiene horario de verano.
        }
    }

    private static CorreoSaliente Armar(
        string para, string asunto, string saludo, string[] parrafos, string? codigo = null, string[]? despues = null)
    {
        despues ??= [];
        static string e(string texto) => WebUtility.HtmlEncode(texto);

        var html =
            "<div style=\"font-family:Arial,sans-serif;max-width:480px;margin:auto;color:#111\">" +
            $"<h2 style=\"margin:0 0 4px\">{e(Sistema)}</h2>" +
            "<hr style=\"border:none;border-top:3px solid #FFC107;margin:8px 0 20px\">" +
            $"<p style=\"font-size:16px;font-weight:bold\">{e(saludo)}</p>" +
            string.Concat(parrafos.Select(p => $"<p style=\"font-size:14px;line-height:20px\">{e(p)}</p>")) +
            (codigo is null
                ? ""
                : $"<p style=\"font-size:32px;font-weight:bold;letter-spacing:8px;text-align:center;" +
                  $"background:#FFF6D5;border-radius:12px;padding:16px\">{e(codigo)}</p>") +
            string.Concat(despues.Select(p => $"<p style=\"font-size:14px;line-height:20px\">{e(p)}</p>")) +
            "<p style=\"font-size:12px;color:#777;margin-top:24px\">Este correo se mandó automáticamente; no lo respondas.</p>" +
            "</div>";

        var texto = string.Join(
            "\n\n",
            new[] { Sistema, saludo }
                .Concat(parrafos)
                .Concat(codigo is null ? [] : [codigo])
                .Concat(despues));

        return new CorreoSaliente(para, asunto, html, texto);
    }
}
