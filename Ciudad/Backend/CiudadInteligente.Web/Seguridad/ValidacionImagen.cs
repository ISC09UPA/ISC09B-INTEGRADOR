using Microsoft.AspNetCore.Http;

namespace CiudadInteligente.Web.Seguridad;

// Valida las fotos que suben la app y la Raspberry: tamaño máximo y tipo real
// (por los primeros bytes del archivo, no por la extensión ni el Content-Type que manda el cliente).
public static class ValidacionImagen
{
    public const long TamanoMaximo = 6 * 1024 * 1024;   // 6 MB

    public static async Task<(bool Valida, string ContentType, string? Error)> ValidarAsync(IFormFile? archivo)
    {
        if (archivo is null || archivo.Length == 0) return (false, "", "No se recibió ninguna foto (campo \"foto\")");
        if (archivo.Length > TamanoMaximo) return (false, "", "La foto supera 6 MB");

        var cabecera = new byte[12];
        await using var stream = archivo.OpenReadStream();
        var leidos = await stream.ReadAsync(cabecera.AsMemory(0, cabecera.Length));
        if (leidos < 4) return (false, "", "Archivo de imagen no válido");

        if (cabecera[0] == 0xFF && cabecera[1] == 0xD8 && cabecera[2] == 0xFF) return (true, "image/jpeg", null);
        if (cabecera[0] == 0x89 && cabecera[1] == 0x50 && cabecera[2] == 0x4E && cabecera[3] == 0x47) return (true, "image/png", null);
        if (leidos >= 12 && cabecera[0] == 'R' && cabecera[1] == 'I' && cabecera[2] == 'F' && cabecera[3] == 'F'
            && cabecera[8] == 'W' && cabecera[9] == 'E' && cabecera[10] == 'B' && cabecera[11] == 'P') return (true, "image/webp", null);

        return (false, "", "Formato no soportado: usa JPG, PNG o WEBP");
    }
}
