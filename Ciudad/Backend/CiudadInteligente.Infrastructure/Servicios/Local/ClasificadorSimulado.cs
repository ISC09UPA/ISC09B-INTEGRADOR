using CiudadInteligente.Application.Interfaces;

namespace CiudadInteligente.Infrastructure.Servicios.Local;

// LOCAL / SIMULADO: devuelve un tipo de vehículo determinista según la imagen.
// En Azure se usa ClasificadorAzureVision (se activa con VISION_KEY y VISION_ENDPOINT).
public class ClasificadorSimulado : IClasificadorImagen
{
    private static readonly string[] Tipos = { "Automóvil", "Camioneta", "Motocicleta", "Autobús", "Camión" };

    public async Task<ResultadoClasificacion> ClasificarAsync(Stream imagen, string contentType, CancellationToken ct = default)
    {
        // "huella" sencilla de los primeros bytes para que la misma foto dé el mismo resultado
        var buffer = new byte[4096];
        var leidos = await imagen.ReadAsync(buffer.AsMemory(0, buffer.Length), ct);
        long suma = imagen.CanSeek ? imagen.Length : leidos;
        for (int i = 0; i < leidos; i++) suma = (suma * 31 + buffer[i]) % 1_000_003;

        var tipo = Tipos[(int)(suma % Tipos.Length)];
        return new ResultadoClasificacion
        {
            Tipo = tipo,
            Confianza = 82 + (int)(suma % 16),
            EsVehiculo = true,
            Etiquetas = new List<string> { "vehicle", "road", "street" },
            Motor = "Simulado (configura VISION_KEY para usar Azure)"
        };
    }
}
