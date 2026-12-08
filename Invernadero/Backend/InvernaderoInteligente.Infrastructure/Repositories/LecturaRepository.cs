using InvernaderoInteligente.Application.Interfaces;
using InvernaderoInteligente.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using LecturaEntity = InvernaderoInteligente.Domain.Entities.Lectura;

namespace InvernaderoInteligente.Infrastructure.Repositories;

public sealed class LecturaRepository : ILecturaRepository
{
    private readonly AppDbContext _context;

    public LecturaRepository(AppDbContext context) => _context = context;

    public async Task GuardarLecturasAsync(LoteLecturas lote, CancellationToken ct = default)
    {
        // Mapea el lote a los sensores sembrados (codigo_hardware estable):
        //   temp-01  -> Temperatura  (id_T_Sensor 1)
        //   amb-01   -> Humedad Ambiente (id_T_Sensor 2)
        //   suelo-01 -> Humedad Suelo (promedio de las macetas, id_T_Sensor 3)
        var lecturas = new List<(string Codigo, double Valor)>();
        if (lote.TemperaturaC.HasValue)
            lecturas.Add(("temp-01", lote.TemperaturaC.Value));
        if (lote.HumedadAmbiente.HasValue)
            lecturas.Add(("amb-01", lote.HumedadAmbiente.Value));
        if (lote.Macetas is { Count: > 0 })
            lecturas.Add(("suelo-01", lote.Macetas.Average(m => m.Humedad)));

        if (lecturas.Count == 0)
            return;

        var codigos = lecturas.Select(l => l.Codigo).Distinct().ToArray();
        var sensores = await _context.Sensores
            .Where(s => codigos.Contains(s.codigo_hardware))
            .ToDictionaryAsync(s => s.codigo_hardware, s => s.id_Sensor, ct);

        var ahora = DateTime.UtcNow;
        foreach (var (codigo, valor) in lecturas)
        {
            if (!sensores.TryGetValue(codigo, out var idSensor))
                continue;

            _context.Lecturas.Add(new LecturaEntity
            {
                id_Sensor = idSensor,
                valor = valor,
                fecha_L_Hora = ahora,
            });
        }

        await _context.SaveChangesAsync(ct);
    }
}
