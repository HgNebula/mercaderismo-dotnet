-- 001: tablas del sistema de mercaderismo.
-- Los scripts son VERSIONADOS: DbUp ejecuta cada uno una sola vez y lo anota en la tabla dbo.SchemaVersions.
-- Nunca se edita un script ya aplicado: un cambio nuevo se hace en un script nuevo (002, 003...).

CREATE TABLE dbo.Usuarios
(
    Id            BIGINT        IDENTITY(1,1) NOT NULL,
    Username      NVARCHAR(50)  NOT NULL,
    PasswordHash  NVARCHAR(100) NOT NULL,          -- hash BCrypt, nunca la clave en texto
    Nombre        NVARCHAR(100) NOT NULL,
    Rol           NVARCHAR(20)  NOT NULL,
    Activo        BIT           NOT NULL CONSTRAINT DF_Usuarios_Activo DEFAULT 1,
    CONSTRAINT PK_Usuarios PRIMARY KEY (Id),
    CONSTRAINT UQ_Usuarios_Username UNIQUE (Username),
    CONSTRAINT CK_Usuarios_Rol CHECK (Rol IN ('ADMIN', 'ANALISTA', 'MERCADERISTA'))
);
GO

CREATE TABLE dbo.Locales
(
    Id         BIGINT        IDENTITY(1,1) NOT NULL,
    Codigo     NVARCHAR(30)  NOT NULL,
    Nombre     NVARCHAR(150) NOT NULL,
    Ciudad     NVARCHAR(80)  NOT NULL,
    Direccion  NVARCHAR(250) NOT NULL,
    Latitud    FLOAT         NOT NULL,
    Longitud   FLOAT         NOT NULL,
    CONSTRAINT PK_Locales PRIMARY KEY (Id),
    CONSTRAINT UQ_Locales_Codigo UNIQUE (Codigo),
    CONSTRAINT CK_Locales_Latitud CHECK (Latitud BETWEEN -90 AND 90),
    CONSTRAINT CK_Locales_Longitud CHECK (Longitud BETWEEN -180 AND 180)
);
GO

CREATE TABLE dbo.PlanesSemanales
(
    Id               BIGINT       IDENTITY(1,1) NOT NULL,
    Mercaderista     NVARCHAR(50) NOT NULL,        -- username del usuario con rol MERCADERISTA
    LocalId          BIGINT       NOT NULL,
    FechaPlaneada    DATE         NOT NULL,
    Estado           NVARCHAR(20) NOT NULL CONSTRAINT DF_Planes_Estado DEFAULT 'PENDIENTE',
    SalidaPendiente  BIT          NOT NULL CONSTRAINT DF_Planes_SalidaPendiente DEFAULT 0,
    CreadoPor        NVARCHAR(50) NULL,
    CONSTRAINT PK_PlanesSemanales PRIMARY KEY (Id),
    CONSTRAINT FK_Planes_Usuarios FOREIGN KEY (Mercaderista) REFERENCES dbo.Usuarios (Username),
    CONSTRAINT FK_Planes_Locales  FOREIGN KEY (LocalId)      REFERENCES dbo.Locales (Id),
    CONSTRAINT CK_Planes_Estado CHECK (Estado IN ('PENDIENTE', 'EN_CURSO', 'REALIZADA', 'NO_REALIZADA', 'POR_REVISAR')),
    -- Regla de negocio: un punto de venta admite una sola visita planeada por día, sin importar el mercaderista.
    CONSTRAINT UQ_Planes_Local_Fecha UNIQUE (LocalId, FechaPlaneada)
);
GO

-- Las consultas de la app siempre filtran por mercaderista y fecha.
CREATE INDEX IX_Planes_Mercaderista_Fecha ON dbo.PlanesSemanales (Mercaderista, FechaPlaneada);
GO

CREATE TABLE dbo.Marcaciones
(
    Id               BIGINT        IDENTITY(1,1) NOT NULL,
    PlanId           BIGINT        NULL,
    Tipo             NVARCHAR(10)  NOT NULL,
    Mercaderista     NVARCHAR(50)  NOT NULL,
    LocalId          BIGINT        NOT NULL,
    LatitudReal      FLOAT         NOT NULL,
    LongitudReal     FLOAT         NOT NULL,
    DistanciaMetros  FLOAT         NOT NULL,
    Validada         BIT           NOT NULL,
    Justificacion    NVARCHAR(500) NULL,
    FotoArchivo      NVARCHAR(200) NULL,
    CreadoEn         DATETIME2(0)  NOT NULL,        -- siempre en UTC
    Revision         NVARCHAR(12)  NULL,            -- OK | SOSPECHOSA (la pone un analista)
    RevisadoPor      NVARCHAR(50)  NULL,
    CONSTRAINT PK_Marcaciones PRIMARY KEY (Id),
    CONSTRAINT FK_Marcaciones_Planes    FOREIGN KEY (PlanId)       REFERENCES dbo.PlanesSemanales (Id),
    CONSTRAINT FK_Marcaciones_Usuarios  FOREIGN KEY (Mercaderista) REFERENCES dbo.Usuarios (Username),
    CONSTRAINT FK_Marcaciones_Locales   FOREIGN KEY (LocalId)      REFERENCES dbo.Locales (Id),
    CONSTRAINT CK_Marcaciones_Tipo      CHECK (Tipo IN ('ENTRADA', 'SALIDA')),
    CONSTRAINT CK_Marcaciones_Revision  CHECK (Revision IS NULL OR Revision IN ('OK', 'SOSPECHOSA'))
);
GO

CREATE INDEX IX_Marcaciones_Mercaderista_Fecha ON dbo.Marcaciones (Mercaderista, CreadoEn DESC);
GO

-- Para la bandeja del analista: marcaciones fuera de rango y aún sin revisar.
CREATE INDEX IX_Marcaciones_PorRevisar ON dbo.Marcaciones (Validada, Revision, CreadoEn DESC);
GO
