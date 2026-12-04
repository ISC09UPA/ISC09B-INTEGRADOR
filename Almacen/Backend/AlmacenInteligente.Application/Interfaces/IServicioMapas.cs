namespace AlmacenInteligente.Application.Interfaces;

// Punto en el mapa (grados decimales).
public record PuntoMapa(double Lat, double Lon);

// Ruta calculada: distancia, duración y trazo (para dibujar la línea en la imagen).
public record RutaCalculada(double DistanciaMetros, double DuracionSegundos, List<PuntoMapa> Trazo);

// Azure Maps: Route Directions (2025-01-01) y Get Map Static Image (Render 2024-04-01).
public interface IServicioMapas
{
    bool Configurado { get; }

    // Ruta en auto del origen al destino, o null si Maps no respondió.
    Task<RutaCalculada?> CalcularRutaAsync(PuntoMapa origen, PuntoMapa destino, CancellationToken ct = default);

    // PNG con un pin en el origen, otro en el destino y la línea de la ruta, o null si falló.
    Task<byte[]?> ObtenerMapaAsync(PuntoMapa origen, PuntoMapa destino, List<PuntoMapa> trazo, CancellationToken ct = default);
}
