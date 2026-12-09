using CiudadInteligente.Application;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Application.Services;
using CiudadInteligente.Infrastructure.Configuracion;
using CiudadInteligente.Infrastructure.Consumidores;
using CiudadInteligente.Infrastructure.Data;
using CiudadInteligente.Infrastructure.Repositories;
using CiudadInteligente.Infrastructure.Servicios.Azure;
using CiudadInteligente.Infrastructure.Servicios.Local;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CiudadInteligente.Infrastructure;

// Qué hace cada proceso (host) con las colas
public class OpcionesHost
{
    public string NombreServicio { get; set; } = "local";
    public bool ConsumirTelemetria { get; set; }     // procesa la cola "telemetria"
    public bool ConsumirAlertas { get; set; }        // manda las notificaciones de la cola "alertas"
    public string CarpetaUploads { get; set; } = Path.Combine(AppContext.BaseDirectory, "wwwroot", "uploads");
}

public static class DependencyInjection
{
    // Registra TODO: opciones, servicios de negocio, base de datos, repositorios y adaptadores.
    // Cada adaptador elige su versión LOCAL o AZURE según las variables de entorno.
    // => Para conectar Azure NO hay que cambiar código: solo configurar las variables.
    public static IServiceCollection AddCiudadInteligente(this IServiceCollection services, IConfiguration configuration, OpcionesHost host)
    {
        var azure = ConfiguracionAzure.Desde(configuration);
        services.AddSingleton(azure);
        services.AddSingleton(host);

        var opciones = new OpcionesCiudad();
        configuration.GetSection("Ciudad").Bind(opciones);
        services.AddSingleton(opciones);
        services.AddSingleton<IReloj, RelojSistema>();

        var semilla = new OpcionesSemilla();
        configuration.GetSection("Semilla").Bind(semilla);
        semilla.PasswordAdmin = ConfiguracionAzure.Leer(configuration, "SEMILLA_PASSWORD_ADMIN") ?? semilla.PasswordAdmin;
        services.AddSingleton(semilla);

        services.AddHttpClient();

        // ---------- Base de datos ----------
        if (azure.UsaSqlServer)
        {
            services.AddDbContext<CiudadDbContext>(o => o.UseSqlServer(azure.SqlConnectionString, sql =>
            {
                // Azure SQL serverless se pausa; la primera conexión puede tardar ~1 minuto
                sql.EnableRetryOnFailure(maxRetryCount: 6, maxRetryDelay: TimeSpan.FromSeconds(15), errorNumbersToAdd: null);
                sql.CommandTimeout(60);
            }));
        }
        else
        {
            services.AddDbContext<CiudadDbContext>(o => o.UseSqlite(azure.SqliteConnectionString));
        }

        // ---------- Repositorios (DAOs) ----------
        services.AddScoped<IUnidadDeTrabajo, UnidadDeTrabajo>();
        services.AddScoped<IUsuarioRepository, UsuarioRepository>();
        services.AddScoped<ICruceRepository, CruceRepository>();
        services.AddScoped<IEventoRepository, EventoRepository>();
        services.AddScoped<IConteoHoraRepository, ConteoHoraRepository>();
        services.AddScoped<IAlertaRepository, AlertaRepository>();
        services.AddScoped<IReporteRepository, ReporteRepository>();
        services.AddScoped<IComandoRepository, ComandoRepository>();
        services.AddScoped<IDispositivoNotificacionRepository, DispositivoNotificacionRepository>();

        // ---------- Servicios de negocio ----------
        services.AgregarServiciosDeNegocio();

        // ---------- Adaptadores externos: local o Azure ----------
        AgregarAdaptadores(services, azure, host);

        return services;
    }

    public static IServiceCollection AgregarServiciosDeNegocio(this IServiceCollection services)
    {
        services.AddScoped<ComandoService>();
        services.AddScoped<GeneradorAlertas>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ICruceService, CruceService>();
        services.AddScoped<IDispositivoService, DispositivoService>();
        services.AddScoped<ITelemetriaService, TelemetriaService>();
        services.AddScoped<IEstadisticasService, EstadisticasService>();
        services.AddScoped<IAlertaService, AlertaService>();
        services.AddScoped<IReporteService, ReporteService>();
        return services;
    }

    private static void AgregarAdaptadores(IServiceCollection services, ConfiguracionAzure azure, OpcionesHost host)
    {
        // Fotos
        if (azure.UsaBlob) services.AddSingleton<IAlmacenImagenes, AlmacenImagenesBlob>();
        else services.AddSingleton<IAlmacenImagenes>(new AlmacenImagenesLocal(host.CarpetaUploads));

        // Clasificación de vehículos
        // 1) modelo propio de Custom Vision (Carro / moto / chocado), con Computer Vision de respaldo si existe
        // 2) Computer Vision general  3) simulado
        if (azure.UsaVision) services.AddScoped<ClasificadorAzureVision>();
        if (azure.UsaCustomVision) services.AddScoped<IClasificadorImagen, ClasificadorCustomVision>();
        else if (azure.UsaVision) services.AddScoped<IClasificadorImagen>(sp => sp.GetRequiredService<ClasificadorAzureVision>());
        else services.AddScoped<IClasificadorImagen, ClasificadorSimulado>();

        // Comandos a la Raspberry
        if (azure.UsaIoTHub) services.AddSingleton<IEnviadorComandos, EnviadorComandosIoTHub>();
        else services.AddSingleton<IEnviadorComandos, EnviadorComandosLocal>();

        // Notificaciones push
        services.AddSingleton<NotificadorConsola>();
        if (azure.UsaNotificationHubs) services.AddSingleton<NotificadorNotificationHubs>();
        if (azure.ExpoPushHabilitado) services.AddSingleton<NotificadorExpo>();
        services.AddSingleton<INotificador>(sp =>
        {
            var lista = new List<INotificador> { sp.GetRequiredService<NotificadorConsola>() };
            if (azure.UsaNotificationHubs) lista.Add(sp.GetRequiredService<NotificadorNotificationHubs>());
            if (azure.ExpoPushHabilitado) lista.Add(sp.GetRequiredService<NotificadorExpo>());
            return new NotificadorCompuesto(lista, sp.GetRequiredService<ILogger<NotificadorCompuesto>>());
        });

        // Colas
        if (azure.UsaServiceBus)
        {
            services.AddSingleton<ClienteServiceBus>();
            services.AddSingleton<IPublicadorEventos, PublicadorEventosServiceBus>();
            services.AddSingleton<IColaTelemetria, ColaTelemetriaServiceBus>();
            if (host.ConsumirAlertas) services.AddHostedService<ConsumidorAlertasServiceBus>();
            if (host.ConsumirTelemetria) services.AddHostedService<ConsumidorTelemetriaServiceBus>();
        }
        else
        {
            services.AddSingleton<CanalTelemetria>();
            services.AddSingleton<CanalAlertas>();
            services.AddSingleton<IColaTelemetria, ColaTelemetriaEnMemoria>();
            services.AddHostedService<ConsumidorTelemetriaEnMemoria>();   // sin Service Bus el mismo proceso procesa lo que recibe
            services.AddHostedService<MonitorDispositivoLocal>();

            if (host.ConsumirAlertas)
            {
                services.AddSingleton<IPublicadorEventos, PublicadorEventosEnMemoria>();
                services.AddHostedService<ConsumidorAlertasEnMemoria>();
            }
            else
            {
                services.AddSingleton<IPublicadorEventos, PublicadorEventosNulo>();
            }
        }
    }

    // Crea las tablas (si la base está vacía) y los datos iniciales
    public static async Task InicializarBaseDatosAsync(this IServiceProvider servicios, IConfiguration configuration)
    {
        using var scope = servicios.CreateScope();
        var log = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("BaseDatos");
        var db = scope.ServiceProvider.GetRequiredService<CiudadDbContext>();
        var semilla = scope.ServiceProvider.GetRequiredService<OpcionesSemilla>();

        if (configuration.GetValue("BaseDatos:CrearTablas", true))
        {
            // EnsureCreated solo crea tablas si la base NO tiene ninguna.
            // En Azure SQL ejecuten primero Database/cruce_db.sql (reemplaza las 6 tablas originales).
            var creada = await db.Database.EnsureCreatedAsync();
            if (creada) log.LogInformation("Base de datos creada");
        }

        if (configuration.GetValue("BaseDatos:Sembrar", true))
        {
            try
            {
                DbSeeder.Sembrar(db, semilla);
            }
            catch (Exception ex)
            {
                log.LogError(ex, "No se pudieron crear los datos iniciales. Si es Azure SQL con las tablas del script " +
                                 "original, ejecuten Database/cruce_db.sql y reinicien el servicio.");
                throw;
            }
        }
    }
}
