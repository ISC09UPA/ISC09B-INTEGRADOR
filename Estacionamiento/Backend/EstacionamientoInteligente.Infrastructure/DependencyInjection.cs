using EstacionamientoInteligente.Application.Interfaces.Externos;
using EstacionamientoInteligente.Domain.DAOs;
using EstacionamientoInteligente.Infrastructure.Azure.Blob;
using EstacionamientoInteligente.Infrastructure.Azure.Correo;
using EstacionamientoInteligente.Infrastructure.Azure.ServiceBus;
using EstacionamientoInteligente.Infrastructure.Azure.Vision;
using EstacionamientoInteligente.Infrastructure.DAOs;
using EstacionamientoInteligente.Infrastructure.Data;
using EstacionamientoInteligente.Infrastructure.Locales;
using EstacionamientoInteligente.Infrastructure.Seguridad;
using EstacionamientoInteligente.Infrastructure.Tareas;
using Azure.Messaging.ServiceBus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace EstacionamientoInteligente.Infrastructure;

/// <summary>
/// Registra todo lo de Infrastructure: base de datos, DAOs, seguridad y servicios externos.
/// Se llama desde Program.cs con <c>AddInfrastructure(builder.Configuration)</c>.
/// </summary>
public static class DependencyInjection
{
    public const string NombreCadenaConexion = "EstacionamientoDb";
    public const string ClaveProveedor = "BaseDatos:Proveedor";

    /// <summary>True si la configuración pide SQLite (desarrollo). Cualquier otro valor es SQL Server (Azure).</summary>
    public static bool UsaSqlite(IConfiguration configuration) =>
        string.Equals(configuration[ClaveProveedor], "Sqlite", StringComparison.OrdinalIgnoreCase);

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Base de datos: SQLite (un archivo .db, no hay que instalar nada) en desarrollo, Azure SQL en producción.
        // Se elige con BaseDatos:Proveedor ("Sqlite" o "SqlServer").
        // La cadena de Azure nunca va en git: se configura como ConnectionStrings__EstacionamientoDb.
        var cadena = configuration.GetConnectionString(NombreCadenaConexion);
        if (string.IsNullOrWhiteSpace(cadena))
            throw new InvalidOperationException(
                $"Falta la cadena de conexión \"{NombreCadenaConexion}\". " +
                "En desarrollo va en appsettings.Development.json; en Azure, en Connection strings.");

        var usarSqlite = UsaSqlite(configuration);
        services.AddDbContext<EstacionamientoDbContext>(o =>
        {
            if (usarSqlite)
                o.UseSqlite(cadena);
            else
                o.UseSqlServer(cadena);
        });

        services.AddScoped<IUnidadDeTrabajo, UnidadDeTrabajo>();
        services.AddScoped<IUsuarioDao, UsuarioDao>();
        services.AddScoped<IVehiculoDao, VehiculoDao>();
        services.AddScoped<ICajonDao, CajonDao>();
        services.AddScoped<IAccesoDao, AccesoDao>();
        services.AddScoped<IAlertaDao, AlertaDao>();
        services.AddScoped<IEventoSensorDao, EventoSensorDao>();

        // Seguridad.
        services.Configure<OpcionesJwt>(configuration.GetSection(OpcionesJwt.Seccion));
        services.AddSingleton<IGeneradorToken, GeneradorToken>();
        services.AddSingleton<IHasherContrasenas, HasherContrasenas>();
        services.TryAddSingleton(TimeProvider.System);

        // Semilla del administrador (ver InicializadorBaseDatos).
        services.Configure<OpcionesAdministrador>(configuration.GetSection(OpcionesAdministrador.Seccion));

        // Servicios externos: cada uno usa Azure si su llave está configurada (user-secrets o Azure);
        // si no, una versión local para poder trabajar sin la nube.
        services.AddHttpContextAccessor();

        services.Configure<OpcionesBlob>(configuration.GetSection(OpcionesBlob.Seccion));
        if (Configurado(configuration, $"{OpcionesBlob.Seccion}:ConnectionString"))
            services.AddSingleton<IAlmacenFotos, AlmacenFotosBlob>();
        else
            services.AddSingleton<IAlmacenFotos, AlmacenFotosLocal>();

        // Vision: Computer Vision lee la placa y Custom Vision (opcional) el tipo de vehículo.
        services.Configure<OpcionesComputerVision>(configuration.GetSection(OpcionesComputerVision.Seccion));
        services.Configure<OpcionesCustomVision>(configuration.GetSection(OpcionesCustomVision.Seccion));
        var vision = configuration.GetSection(OpcionesComputerVision.Seccion).Get<OpcionesComputerVision>() ?? new();
        var custom = configuration.GetSection(OpcionesCustomVision.Seccion).Get<OpcionesCustomVision>() ?? new();
        if (vision.Configurado || custom.Configurado)
        {
            services.AddHttpClient(nameof(LectorPlacasAzure), c => c.Timeout = TimeSpan.FromSeconds(15));
            services.AddSingleton<ILectorPlacas, LectorPlacasAzure>();
        }
        else
        {
            services.AddSingleton<ILectorPlacas, LectorPlacasSinAzure>();
        }
        // Service Bus: comandos a la Pi (comandos-maqueta) y escucha de sus eventos (eventos-maqueta).
        services.Configure<OpcionesServiceBus>(configuration.GetSection(OpcionesServiceBus.Seccion));
        if (Configurado(configuration, $"{OpcionesServiceBus.Seccion}:ConnectionString"))
        {
            services.AddSingleton(sp => new ServiceBusClient(
                sp.GetRequiredService<IOptions<OpcionesServiceBus>>().Value.ConnectionString));
            services.AddSingleton<IComandosMaqueta, ComandosMaquetaServiceBus>();
            services.AddHostedService<ConsumidorEventosMaqueta>();
        }
        else
        {
            services.AddSingleton<IComandosMaqueta, ComandosMaquetaLocal>();
        }
        // Correos (Azure Communication Services · Email): bienvenida, inicio de sesión y recuperar contraseña.
        // Se mandan en segundo plano desde ColaCorreos; sin la llave solo se escriben en la consola.
        services.Configure<OpcionesCorreo>(configuration.GetSection(OpcionesCorreo.Seccion));
        if (Configurado(configuration, $"{OpcionesCorreo.Seccion}:ConnectionString"))
            services.AddSingleton<ITransporteCorreo, TransporteCorreoAzure>();
        else
            services.AddSingleton<ITransporteCorreo, TransporteCorreoLocal>();
        services.AddSingleton<ColaCorreos>();
        services.AddSingleton<IEnviadorCorreos>(sp => sp.GetRequiredService<ColaCorreos>());
        services.AddHostedService(sp => sp.GetRequiredService<ColaCorreos>());
        services.AddSingleton<IAlmacenCodigosRecuperacion, AlmacenCodigosEnMemoria>();

        // INotificadorTiempoReal no va aquí: lo registra la API porque usa su hub de SignalR.

        // Procesos en segundo plano.
        services.AddHostedService<RevisionAutosSinCajon>();

        return services;
    }

    /// <summary>True si la clave tiene un valor; así se decide entre Azure y la versión local.</summary>
    private static bool Configurado(IConfiguration configuration, string clave) =>
        !string.IsNullOrWhiteSpace(configuration[clave]);
}
