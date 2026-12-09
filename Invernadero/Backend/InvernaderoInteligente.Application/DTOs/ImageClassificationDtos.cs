// DTOs/ImageClassificationDtos.cs
public record PredictionDto(string Tag, double Probability);

public record ImageClassificationResultDto(
    string BlobName,
    string? TopTag,
    double TopProbability,
    IReadOnlyList<PredictionDto> Predictions,
    DateTime ClassifiedAtUtc);

public record ClassifyRequestDto(string BlobName);

// Resultado de clasificación persistido (tabla Clasificaciones).
// La app móvil rota estos registros cada 30 minutos.
public record ClasificacionDto(
    int Id,
    string BlobName,
    string? TopTag,
    double TopProbability,
    DateTime Fecha);