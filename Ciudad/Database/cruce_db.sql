/* =====================================================================
   CRUCE INTELIGENTE · Script de la base cruce_db (Azure SQL)
   ---------------------------------------------------------------------
   Coincide con el modelo de Entity Framework del backend
   (Backend/CiudadInteligente.Infrastructure/Data/CiudadDbContext.cs).

   QUÉ CAMBIA RESPECTO AL SCRIPT ORIGINAL (las 6 tablas que ya crearon):
     * Usuarios     igual + columna Detalle
     * Eventos      igual + columnas Densidad (cámara) y Vehiculos (lecturas agregadas)
     * ConteoHora   igual + MuestrasEspera, DensidadPromedio, MuestrasDensidad (promedios incrementales)
     * Alertas      igual + Titulo, Severidad, Notificada
     * Incidentes   igual + AtendidoEn (Estado ahora: abierto, en_revision, atendido, descartado)
     * EstadoCruce  SE REEMPLAZA por Cruces + Carriles (la original solo tenía columnas para 2 carriles)
     * NUEVAS       Comandos (bitácora de órdenes a la Raspberry) y DispositivosNotificacion (push)

   CÓMO EJECUTARLO
     Portal de Azure > cruce_db > Editor de consultas > iniciar sesión con el
     administrador del servidor > pegar TODO este script > Ejecutar.
     Después, al arrancar el microservicio de usuarios se crean el administrador,
     el cruce con sus 4 carriles y (si Semilla__DatosDemo=true) datos de ejemplo.

   ⚠ BORRA las tablas existentes. Según la documentación del equipo están vacías.
   ===================================================================== */

-- ---------- 1. Borrar tablas anteriores (orden por llaves foráneas) ----------
IF OBJECT_ID('dbo.DispositivosNotificacion', 'U') IS NOT NULL DROP TABLE dbo.DispositivosNotificacion;
IF OBJECT_ID('dbo.Incidentes', 'U') IS NOT NULL DROP TABLE dbo.Incidentes;
IF OBJECT_ID('dbo.Comandos', 'U') IS NOT NULL DROP TABLE dbo.Comandos;
IF OBJECT_ID('dbo.Carriles', 'U') IS NOT NULL DROP TABLE dbo.Carriles;
IF OBJECT_ID('dbo.Cruces', 'U') IS NOT NULL DROP TABLE dbo.Cruces;
IF OBJECT_ID('dbo.EstadoCruce', 'U') IS NOT NULL DROP TABLE dbo.EstadoCruce;
IF OBJECT_ID('dbo.ConteoHora', 'U') IS NOT NULL DROP TABLE dbo.ConteoHora;
IF OBJECT_ID('dbo.Eventos', 'U') IS NOT NULL DROP TABLE dbo.Eventos;
IF OBJECT_ID('dbo.Alertas', 'U') IS NOT NULL DROP TABLE dbo.Alertas;
IF OBJECT_ID('dbo.Usuarios', 'U') IS NOT NULL DROP TABLE dbo.Usuarios;
GO

-- ---------- 2. Usuarios: login y roles de la app ----------
CREATE TABLE dbo.Usuarios (
    Id            INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Usuarios PRIMARY KEY,
    Nombre        NVARCHAR(100) NOT NULL,
    Email         NVARCHAR(150) NOT NULL,
    PasswordHash  NVARCHAR(200) NOT NULL,          -- PBKDF2-SHA256 con sal (nunca la contraseña)
    Rol           NVARCHAR(20)  NOT NULL,
    Detalle       NVARCHAR(200) NULL,
    CreadoEn      DATETIME2     NOT NULL CONSTRAINT DF_Usuarios_CreadoEn DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_Usuarios_Rol CHECK (Rol IN ('admin','ciudadano'))
);
CREATE UNIQUE INDEX IX_Usuarios_Email ON dbo.Usuarios (Email);

-- ---------- 3. Cruces + Carriles: estado más reciente (sustituye a EstadoCruce) ----------
CREATE TABLE dbo.Cruces (
    Id                    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cruces PRIMARY KEY,
    Nombre                NVARCHAR(120) NOT NULL,
    DeviceId              NVARCHAR(50)  NOT NULL,      -- raspberry-cruce-01 (IoT Hub)
    Modo                  NVARCHAR(15)  NOT NULL,      -- fijo | adaptativo
    FaseActiva            NVARCHAR(30)  NOT NULL,      -- NorteSur | EsteOeste
    Emergencia            BIT           NOT NULL,
    TiempoVerdeNorteSur   INT           NOT NULL,
    TiempoVerdeEsteOeste  INT           NOT NULL,
    PlanEnviadoEn         DATETIME2     NULL,
    PeatonalSolicitado    BIT           NOT NULL,
    PeatonalSolicitadoEn  DATETIME2     NULL,
    UltimaTelemetria      DATETIME2     NULL,
    UltimaCapturaRef      NVARCHAR(400) NULL,          -- blob de la última foto de la cámara
    UltimaCapturaEn       DATETIME2     NULL,
    ActualizadoEn         DATETIME2     NOT NULL
);
CREATE UNIQUE INDEX IX_Cruces_DeviceId ON dbo.Cruces (DeviceId);

CREATE TABLE dbo.Carriles (
    Id                     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Carriles PRIMARY KEY,
    CruceId                INT          NOT NULL CONSTRAINT FK_Carriles_Cruces_CruceId
                                        REFERENCES dbo.Cruces (Id) ON DELETE CASCADE,
    Numero                 TINYINT      NOT NULL,      -- 1 Norte, 2 Sur, 3 Este, 4 Oeste (columna Carril de Eventos)
    Nombre                 NVARCHAR(20) NOT NULL,
    Fase                   NVARCHAR(30) NOT NULL,
    EnCola                 INT          NOT NULL,      -- sensores IR
    EsperaSegundos         INT          NOT NULL,
    Densidad               INT          NOT NULL,      -- cámara 0-100
    DensidadActualizadaEn  DATETIME2    NULL,
    IndiceCongestion       INT          NOT NULL,      -- fusión IR + cámara
    SensoresEnDesacuerdo   BIT          NOT NULL,
    ActualizadoEn          DATETIME2    NOT NULL
);
CREATE UNIQUE INDEX IX_Carriles_CruceId_Numero ON dbo.Carriles (CruceId, Numero);

-- ---------- 4. Eventos: histórico crudo de la Raspberry ----------
CREATE TABLE dbo.Eventos (
    Id         BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Eventos PRIMARY KEY,
    DeviceId   NVARCHAR(50) NOT NULL,
    Fecha      DATETIME2    NOT NULL,
    Tipo       NVARCHAR(30) NOT NULL,   -- llegada, paso, fase, boton_peatonal, cambio_modo, lectura, comando_confirmado
    Carril     TINYINT      NULL,
    Modo       NVARCHAR(15) NULL,       -- fijo o adaptativo
    Fase       NVARCHAR(30) NULL,
    EnCola     INT          NULL,
    EsperaSeg  DECIMAL(8,2) NULL,
    Densidad   INT          NULL,
    Vehiculos  INT          NULL
);
CREATE INDEX IX_Eventos_Fecha ON dbo.Eventos (Fecha);

-- ---------- 5. ConteoHora: vehículos y espera por hora, carril y modo ----------
CREATE TABLE dbo.ConteoHora (
    Id                 INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ConteoHora PRIMARY KEY,
    Hora               DATETIME2    NOT NULL,   -- UTC redondeada a la hora
    Carril             TINYINT      NOT NULL,
    Modo               NVARCHAR(15) NOT NULL,
    Vehiculos          INT          NOT NULL CONSTRAINT DF_ConteoHora_Vehiculos DEFAULT 0,
    EsperaPromedioSeg  DECIMAL(8,2) NULL,
    MuestrasEspera     INT          NOT NULL CONSTRAINT DF_ConteoHora_MuestrasEspera DEFAULT 0,
    DensidadPromedio   DECIMAL(5,2) NULL,
    MuestrasDensidad   INT          NOT NULL CONSTRAINT DF_ConteoHora_MuestrasDensidad DEFAULT 0
);
CREATE UNIQUE INDEX UQ_ConteoHora ON dbo.ConteoHora (Hora, Carril, Modo);

-- ---------- 6. Alertas para el administrador ----------
CREATE TABLE dbo.Alertas (
    Id          INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Alertas PRIMARY KEY,
    Fecha       DATETIME2     NOT NULL CONSTRAINT DF_Alertas_Fecha DEFAULT SYSUTCDATETIME(),
    Tipo        NVARCHAR(30)  NOT NULL,   -- congestion, incidente, emergencia, camara, dispositivo, normal
    Severidad   NVARCHAR(20)  NOT NULL,   -- alta, media, info, ok
    Carril      TINYINT       NULL,
    Titulo      NVARCHAR(120) NOT NULL,
    Mensaje     NVARCHAR(300) NOT NULL,
    Atendida    BIT           NOT NULL CONSTRAINT DF_Alertas_Atendida DEFAULT 0,
    Notificada  BIT           NOT NULL CONSTRAINT DF_Alertas_Notificada DEFAULT 0
);
CREATE INDEX IX_Alertas_Fecha ON dbo.Alertas (Fecha);

-- ---------- 7. Incidentes: reportes del ciudadano con foto y clasificación ----------
CREATE TABLE dbo.Incidentes (
    Id             INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Incidentes PRIMARY KEY,
    Fecha          DATETIME2     NOT NULL CONSTRAINT DF_Incidentes_Fecha DEFAULT SYSUTCDATETIME(),
    UsuarioId      INT           NOT NULL CONSTRAINT FK_Incidentes_Usuarios_UsuarioId REFERENCES dbo.Usuarios (Id),
    TipoIncidente  NVARCHAR(30)  NOT NULL,
    TipoVehiculo   NVARCHAR(30)  NULL,       -- lo clasifica Computer Vision
    Confianza      DECIMAL(5,2)  NULL,
    UrlFoto        NVARCHAR(400) NOT NULL,   -- ruta del blob (el contenedor es privado; la app recibe un enlace SAS)
    Descripcion    NVARCHAR(500) NULL,
    Estado         NVARCHAR(20)  NOT NULL CONSTRAINT DF_Incidentes_Estado DEFAULT 'abierto',
    AtendidoEn     DATETIME2     NULL,
    CONSTRAINT CK_Incidentes_Tipo CHECK (TipoIncidente IN ('mal_estacionado','accidente','obstruccion'))
);
CREATE INDEX IX_Incidentes_Fecha ON dbo.Incidentes (Fecha);
CREATE INDEX IX_Incidentes_UsuarioId ON dbo.Incidentes (UsuarioId);

-- ---------- 8. Comandos: órdenes enviadas a la Raspberry (bitácora) ----------
CREATE TABLE dbo.Comandos (
    Id             INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Comandos PRIMARY KEY,
    DeviceId       NVARCHAR(50)   NOT NULL,
    Fecha          DATETIME2      NOT NULL,
    Tipo           NVARCHAR(30)   NOT NULL,   -- cambio_modo, fase_manual, emergencia, plan_adaptativo
    Datos          NVARCHAR(1000) NOT NULL,   -- JSON
    Estado         NVARCHAR(20)   NOT NULL,   -- pendiente, enviado, confirmado, fallido
    UsuarioId      INT            NULL,       -- administrador que lo ordenó (NULL = el algoritmo)
    ActualizadoEn  DATETIME2      NOT NULL
);
CREATE INDEX IX_Comandos_DeviceId_Estado ON dbo.Comandos (DeviceId, Estado);

-- ---------- 9. DispositivosNotificacion: teléfonos registrados para push ----------
CREATE TABLE dbo.DispositivosNotificacion (
    Id             INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DispositivosNotificacion PRIMARY KEY,
    UsuarioId      INT           NOT NULL CONSTRAINT FK_DispositivosNotificacion_Usuarios_UsuarioId
                                 REFERENCES dbo.Usuarios (Id) ON DELETE CASCADE,
    Token          NVARCHAR(500) NOT NULL,
    TipoToken      NVARCHAR(10)  NOT NULL,   -- fcm, apns, expo
    Plataforma     NVARCHAR(10)  NOT NULL,   -- android, ios, web
    ActualizadoEn  DATETIME2     NOT NULL
);
CREATE UNIQUE INDEX IX_DispositivosNotificacion_Token ON dbo.DispositivosNotificacion (Token);
CREATE INDEX IX_DispositivosNotificacion_UsuarioId ON dbo.DispositivosNotificacion (UsuarioId);
GO

-- ---------- Verificación: deben aparecer 9 tablas ----------
SELECT name FROM sys.tables ORDER BY name;

/* ---------- Consultas útiles para la demostración ----------
SELECT TOP 20 * FROM Eventos ORDER BY Id DESC;                       -- lo último que mandó la Raspberry
SELECT * FROM Carriles;                                               -- estado actual por carril
SELECT Modo, AVG(EsperaPromedioSeg) AS Espera, SUM(Vehiculos) AS Vehiculos
  FROM ConteoHora GROUP BY Modo;                                      -- fijo vs adaptativo
SELECT TOP 20 * FROM Comandos ORDER BY Id DESC;                       -- órdenes a la Raspberry
SELECT TOP 20 * FROM Alertas ORDER BY Id DESC;
*/
