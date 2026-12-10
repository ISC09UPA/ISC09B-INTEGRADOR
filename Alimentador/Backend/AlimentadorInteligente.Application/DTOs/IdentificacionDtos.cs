namespace AlimentadorInteligente.Application.DTOs;

/// <summary>
/// Lo que devuelve POST /api/identificaciones. <see cref="Especie"/> es "Perro", "Gato" u "Otro" y
/// <see cref="Tamano"/> "Pequeño", "Mediano" o "Grande", o null si no se distingue. Con
/// <see cref="EsMascota"/> en false la foto no tenía perro ni gato y los textos van vacíos.
/// </summary>
public record IdentificacionDto(
    bool EsMascota, string Especie, string? Raza, double Confianza, string? Tamano,
    string? Alimentacion, string? Habitat, string? Temperamento, IReadOnlyList<string> Cuidados,
    string? FotoUrl);
