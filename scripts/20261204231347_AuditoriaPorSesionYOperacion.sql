BEGIN TRANSACTION;
GO

ALTER TABLE [Auditorias] ADD [FechaUtc] datetime2 NULL;
GO

ALTER TABLE [Auditorias] ADD [Resultado] nvarchar(24) NULL;
GO

ALTER TABLE [Auditorias] ADD [SesionAuditoriaId] uniqueidentifier NULL;
GO

CREATE TABLE [SesionesAuditoria] (
    [Id] uniqueidentifier NOT NULL,
    [UsuarioId] int NOT NULL,
    [RolesInicio] nvarchar(1000) NOT NULL,
    [InicioUtc] datetime2 NOT NULL,
    [CierreUtc] datetime2 NULL,
    [MotivoCierre] nvarchar(40) NULL,
    [DVH] varchar(64) NULL,
    CONSTRAINT [PK_SesionesAuditoria] PRIMARY KEY ([Id]),
    CONSTRAINT [AK_SesionesAuditoria_Id_UsuarioId] UNIQUE ([Id], [UsuarioId]),
    CONSTRAINT [CK_SesionesAuditoria_Cierre] CHECK (([CierreUtc] IS NULL AND [MotivoCierre] IS NULL) OR ([CierreUtc] IS NOT NULL AND [CierreUtc] >= [InicioUtc] AND [MotivoCierre] IS NOT NULL)),
    CONSTRAINT [CK_SesionesAuditoria_DVH] CHECK ([DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')),
    CONSTRAINT [FK_SesionesAuditoria_Usuarios_UsuarioId] FOREIGN KEY ([UsuarioId]) REFERENCES [Usuarios] ([Id]) ON DELETE NO ACTION
);
GO

CREATE INDEX [IX_Auditorias_Accion_FechaUtc_Id] ON [Auditorias] ([Accion], [FechaUtc], [Id]);
GO

CREATE INDEX [IX_Auditorias_SesionAuditoriaId_FechaUtc_Id] ON [Auditorias] ([SesionAuditoriaId], [FechaUtc], [Id]);
GO

CREATE INDEX [IX_Auditorias_SesionAuditoriaId_UsuarioId] ON [Auditorias] ([SesionAuditoriaId], [UsuarioId]);
GO

ALTER TABLE [Auditorias] ADD CONSTRAINT [CK_Auditorias_Resultado] CHECK ([Resultado] IS NULL OR [Resultado] IN ('Exito','Rechazado','Fallo'));
GO

ALTER TABLE [Auditorias] ADD CONSTRAINT [CK_Auditorias_Sesion] CHECK ([SesionAuditoriaId] IS NULL OR ([UsuarioId] IS NOT NULL AND [FechaUtc] IS NOT NULL));
GO

CREATE INDEX [IX_SesionesAuditoria_UsuarioId_InicioUtc] ON [SesionesAuditoria] ([UsuarioId], [InicioUtc]);
GO

ALTER TABLE [Auditorias] ADD CONSTRAINT [FK_Auditorias_SesionesAuditoria_SesionAuditoriaId_UsuarioId] FOREIGN KEY ([SesionAuditoriaId], [UsuarioId]) REFERENCES [SesionesAuditoria] ([Id], [UsuarioId]) ON DELETE NO ACTION;
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261204231347_AuditoriaPorSesionYOperacion', N'8.0.2');
GO

COMMIT;
GO
