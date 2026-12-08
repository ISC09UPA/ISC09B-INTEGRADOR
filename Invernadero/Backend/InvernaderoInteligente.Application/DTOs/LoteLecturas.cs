public sealed record LoteLecturas(
    string Dispositivo,
    double? TemperaturaC,
    double? HumedadAmbiente,
    IReadOnlyList<LecturaMaceta> Macetas,
    string NivelTanque = "");
public sealed record LecturaMaceta(string Maceta, double Humedad, double? TemperaturaC = null);
