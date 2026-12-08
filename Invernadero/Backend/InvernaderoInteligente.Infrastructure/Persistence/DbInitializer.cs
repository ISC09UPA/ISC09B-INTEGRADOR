using InvernaderoInteligente.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace InvernaderoInteligente.Infrastructure.Persistence;

/// <summary>
/// Garantiza que existan las tablas nuevas (las que NO están en el proyecto SQL
/// `BD/BD-Sembradio`). Se ejecuta al arrancar y es idempotente: si la tabla ya
/// existe no hace nada. Así el backend funciona contra la BD Azure existente sin
/// tener que aplicar la migración EF completa (que además crearía de nuevo las 9
/// tablas ya existentes y fallaría).
/// </summary>
public static class DbInitializer
{
    public static async Task EnsureTablasNuevasAsync(AppDbContext context)
    {
        // Agrega la columna `rol` a la tabla Usuarios si aún no existe
        // (la tabla ya estaba creada en el proyecto SQL `BD/BD-Sembradio`).
        await context.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH(N'[dbo].[Usuarios]', N'rol') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Usuarios] ADD [rol] NVARCHAR(50) NOT NULL
                    CONSTRAINT [DF_Usuarios_rol] DEFAULT (N'Usuario');
            END
            """);

        await context.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID(N'[dbo].[Clasificaciones]', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[Clasificaciones] (
                    [id_Clasificacion]    INT IDENTITY (1,1) NOT NULL,
                    [blobName]            NVARCHAR(255) NOT NULL,
                    [topTag]              NVARCHAR(100) NULL,
                    [topProbability]      FLOAT NOT NULL,
                    [fecha_Clasificacion] DATETIME NOT NULL,
                    CONSTRAINT [PK_Clasificaciones] PRIMARY KEY CLUSTERED ([id_Clasificacion] ASC)
                );
            END
            """);

        await context.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID(N'[dbo].[Predicciones]', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[Predicciones] (
                    [id_Prediccion]    INT IDENTITY (1,1) NOT NULL,
                    [dispositivo]      NVARCHAR(100) NOT NULL,
                    [maceta]           NVARCHAR(50) NOT NULL,
                    [regar]            NVARCHAR(2) NOT NULL,
                    [fecha_Prediccion] DATETIME NOT NULL,
                    CONSTRAINT [PK_Predicciones] PRIMARY KEY CLUSTERED ([id_Prediccion] ASC)
                );
            END
            """);

        await context.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID(N'[dbo].[EventosRiego]', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[EventosRiego] (
                    [id_Evento]    INT IDENTITY (1,1) NOT NULL,
                    [tipo]         NVARCHAR(20) NOT NULL,
                    [duracionSeg]  INT NOT NULL,
                    [litros]       FLOAT NOT NULL,
                    [fecha]        DATETIME NOT NULL,
                    CONSTRAINT [PK_EventosRiego] PRIMARY KEY CLUSTERED ([id_Evento] ASC)
                );
            END
            """);

        await context.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID(N'[dbo].[ConfiguracionRiego]', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ConfiguracionRiego] (
                    [id_Configuracion]   INT IDENTITY (1,1) NOT NULL,
                    [automatico]         BIT NOT NULL,
                    [umbral]             FLOAT NOT NULL,
                    [umbralMin]          FLOAT NOT NULL,
                    [umbralMax]          FLOAT NOT NULL,
                    [bombaEstado]        NVARCHAR(20) NOT NULL,
                    [segundosRestantes]  INT NOT NULL,
                    [focoEncendido]      BIT NOT NULL,
                    [ventanasAbiertas]   BIT NOT NULL,
                    CONSTRAINT [PK_ConfiguracionRiego] PRIMARY KEY CLUSTERED ([id_Configuracion] ASC)
                );
            END
            """);
    }

    /// <summary>
    /// Garantiza el catálogo de sensores que consume el flujo de lecturas:
    /// tipos de sensor (Temperatura=1, Humedad Ambiente=2, Humedad Suelo=3,
    /// Luminosidad=4), un cultivo/especie/maceta genéricos y un sensor por tipo
    /// con `codigo_hardware` estable (usado por LecturaRepository).
    /// Idempotente: si ya existen no hace nada.
    /// </summary>
    public static async Task EnsureSensoresAsync(AppDbContext context)
    {
        var tipos = new (string Nombre, string Unidad)[]
        {
            ("Temperatura", "°C"),
            ("Humedad Ambiente", "%"),
            ("Humedad Suelo", "%"),
            ("Luminosidad", "lux"),
        };
        foreach (var (nombre, unidad) in tipos)
        {
            if (!await context.TipoSensores.AnyAsync(t => t.nombre == nombre))
            {
                context.TipoSensores.Add(new TipoSensor
                {
                    nombre = nombre,
                    unidad_Medida = unidad,
                    fecha_Despliegue = DateTime.UtcNow,
                });
            }
        }
        await context.SaveChangesAsync();

        var cultivo = await context.Cultivos.FirstOrDefaultAsync(c => c.nombre == "Tomate");
        if (cultivo is null)
        {
            cultivo = new Cultivo { nombre = "Tomate", humedad_Min = 40, humedad_Max = 70 };
            context.Cultivos.Add(cultivo);
            await context.SaveChangesAsync();
        }

        var especie = await context.Especies.FirstOrDefaultAsync(e => e.nombre == "Tomate");
        if (especie is null)
        {
            especie = new Especie { nombre = "Tomate" };
            context.Especies.Add(especie);
            await context.SaveChangesAsync();
        }

        var maceta = await context.Macetas.FirstOrDefaultAsync(m => m.etiqueta == "Maceta 1");
        if (maceta is null)
        {
            maceta = new Maceta
            {
                id_Cultivo = cultivo.id_Cultivo,
                id_Planta = especie.id_Planta,
                etiqueta = "Maceta 1",
                Fecha_Siembra = DateTime.UtcNow,
            };
            context.Macetas.Add(maceta);
            await context.SaveChangesAsync();
        }

        var sensores = new (string Codigo, string TipoNombre)[]
        {
            ("temp-01", "Temperatura"),
            ("amb-01", "Humedad Ambiente"),
            ("suelo-01", "Humedad Suelo"),
            ("lux-01", "Luminosidad"),
        };
        foreach (var (codigo, tipoNombre) in sensores)
        {
            if (await context.Sensores.AnyAsync(s => s.codigo_hardware == codigo))
                continue;

            var tipo = await context.TipoSensores.FirstAsync(t => t.nombre == tipoNombre);
            context.Sensores.Add(new Sensor
            {
                id_T_Sensor = tipo.id_T_Sensor,
                id_Maceta = maceta.id_Maceta,
                codigo_hardware = codigo,
                estado = DateTime.UtcNow,
            });
        }
        await context.SaveChangesAsync();
    }

    /// <summary>
    /// Garantiza que exista al menos un usuario administrador para poder
    /// probar los permisos diferenciados. Solo para entornos de desarrollo;
    /// en producción el rol se asigna por otro mecanismo.
    /// </summary>
    public static async Task EnsureDatosSemillaAsync(AppDbContext context)
    {
        const string correoAdmin = "admin@invernadero.app";

        var existeAdmin = await context.Usuarios
            .AnyAsync(u => u.correo == correoAdmin || u.rol == Roles.Administrador);

        if (existeAdmin) return;

        context.Usuarios.Add(new Usuario
        {
            nombre = "Administrador",
            correo = correoAdmin,
            contrasena = BCrypt.Net.BCrypt.HashPassword("Admin1234"),
            rol = Roles.Administrador,
            fecha_Registro = DateTime.UtcNow
        });

        await context.SaveChangesAsync();
    }
}
