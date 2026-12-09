namespace CiudadInteligente.Application;

// Todas las fechas se guardan en UTC. Esta clase las convierte a la hora local del cruce,
// porque en Azure el servidor está en UTC y "ToLocalTime()" daría la hora equivocada.
public interface IReloj
{
    DateTime AhoraUtc { get; }
    DateTime ALocal(DateTime fechaUtc);
    DateTime AhoraLocal { get; }
}

public class RelojSistema : IReloj
{
    private readonly TimeZoneInfo _zona;

    public RelojSistema(OpcionesCiudad opciones)
    {
        _zona = BuscarZona(opciones.ZonaHoraria);
    }

    public DateTime AhoraUtc => DateTime.UtcNow;
    public DateTime AhoraLocal => ALocal(DateTime.UtcNow);

    public DateTime ALocal(DateTime fechaUtc)
    {
        var utc = fechaUtc.Kind == DateTimeKind.Utc ? fechaUtc : DateTime.SpecifyKind(fechaUtc, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utc, _zona);
    }

    private static TimeZoneInfo BuscarZona(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch
        {
            // Windows usa otros nombres de zona
            try { return TimeZoneInfo.FindSystemTimeZoneById("Central Standard Time (Mexico)"); }
            catch { return TimeZoneInfo.Utc; }
        }
    }
}
