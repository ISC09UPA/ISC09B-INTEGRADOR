namespace AlimentadorInteligente.Application;

public static class Constantes
{
    /// <summary>La Pi manda heartbeat cada 5 min; se tolera perder uno.</summary>
    public static readonly TimeSpan ToleranciaHeartbeat = TimeSpan.FromMinutes(10);
    /// <summary>Silencio tras el cual se alerta que el ESP32 o la Pi están sin conexión.</summary>
    public static readonly TimeSpan LimiteSinConexion = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan LimiteSinComer = TimeSpan.FromHours(12);
    /// <summary>Si la Pi no avisa que terminó de vaciar su cola, la sincronización se da por cerrada.</summary>
    public static readonly TimeSpan LimiteSincronizacion = TimeSpan.FromMinutes(30);
    public const double UmbralBajaApetito = 0.70;
    /// <summary>La Pi manda lotes de 100; esto solo evita cuerpos desproporcionados.</summary>
    public const int MaxLote = 500;

    public const string ContenedorFotos = "fotos-dudosas";
    public const string ContenedorOta = "ota";
    public const string ContenedorIdentificaciones = "identificaciones";
    /// <summary>Tamaño máximo de la foto que se manda a Azure OpenAI (el contrato pide 5 MB).</summary>
    public const long MaxTamanoFotoIdentificacion = 5L * 1024 * 1024;
    /// <summary>Tamaño máximo de un firmware o modelo publicado (la flash del ESP32-S3 es de 8 a 16 MB).</summary>
    public const long MaxTamanoArtefactoOta = 32L * 1024 * 1024;

    // Panel de administración
    public const int TamanoPaginaPredeterminado = 25;
    public const int MaxTamanoPagina = 100;
    /// <summary>Máximo de alimentadores en un despliegue OTA masivo.</summary>
    public const int MaxAlimentadoresDespliegue = 200;
    /// <summary>Vigencia de la URL de lectura de una foto dudosa en el panel.</summary>
    public static readonly TimeSpan VigenciaUrlFoto = TimeSpan.FromMinutes(15);
}
