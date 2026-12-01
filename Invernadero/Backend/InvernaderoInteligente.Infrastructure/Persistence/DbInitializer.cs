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
}
