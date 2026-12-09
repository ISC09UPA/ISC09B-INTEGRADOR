namespace CiudadInteligente.Domain.Logica;

// FUSIÓN DE SENSORES (requisito del Proyecto Integrador):
// la decisión del semáforo no depende de una sola fuente. Se combinan
//   1) los sensores infrarrojos del carril (vehículos en cola), y
//   2) la cámara (densidad de tráfico estimada por visión artificial).
// Si una de las dos fuentes no está disponible, se usa la otra sola.
// Si las dos fuentes difieren mucho se marca "en desacuerdo" (posible sensor sucio o cámara tapada).
public static class FusionSensores
{
    public const double PesoInfrarrojo = 0.6;
    public const double PesoCamara = 0.4;
    public const int UmbralDesacuerdo = 50;

    public readonly record struct Resultado(int Indice, int IndiceInfrarrojo, bool EnDesacuerdo);

    /// <param name="enCola">vehículos detectados por los sensores IR (null = sin dato)</param>
    /// <param name="densidadCamara">0 - 100 de la cámara (null = sin cámara)</param>
    /// <param name="capacidadCarril">vehículos que llenan el carril de la maqueta (100 %)</param>
    public static Resultado Calcular(int? enCola, int? densidadCamara, int capacidadCarril)
    {
        capacidadCarril = Math.Max(1, capacidadCarril);

        int? ir = enCola.HasValue
            ? Math.Clamp((int)Math.Round(enCola.Value * 100.0 / capacidadCarril), 0, 100)
            : null;
        int? cam = densidadCamara.HasValue ? Math.Clamp(densidadCamara.Value, 0, 100) : null;

        if (ir is null && cam is null) return new Resultado(0, 0, false);
        if (cam is null) return new Resultado(ir!.Value, ir.Value, false);
        if (ir is null) return new Resultado(cam.Value, 0, false);

        var indice = (int)Math.Round(PesoInfrarrojo * ir.Value + PesoCamara * cam.Value);
        var desacuerdo = Math.Abs(ir.Value - cam.Value) >= UmbralDesacuerdo;
        return new Resultado(Math.Clamp(indice, 0, 100), ir.Value, desacuerdo);
    }

    public static string Nivel(int indice) => indice >= 70 ? "Alta" : indice >= 40 ? "Media" : "Baja";
}
