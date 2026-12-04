namespace AlmacenInteligente.Application.DTOs;

// GET /api/estado/{dispositivoId} (Functions): qué LED prender en la Raspberry.
public record AlertaEspacioDto(string EspacioId, string ProductoId, DateTime Desde);

public record EstadoDispositivoDto(List<AlertaEspacioDto> AlertasActivas, DateTime HoraUtc);
