BEGIN TRANSACTION;
GO

DECLARE @var0 sysname;
SELECT @var0 = [d].[name]
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Vehiculos]') AND [c].[name] = N'ModeloId');
IF @var0 IS NOT NULL EXEC(N'ALTER TABLE [Vehiculos] DROP CONSTRAINT [' + @var0 + '];');
ALTER TABLE [Vehiculos] ALTER COLUMN [ModeloId] int NULL;
GO

DECLARE @var1 sysname;
SELECT @var1 = [d].[name]
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Vehiculos]') AND [c].[name] = N'MarcaId');
IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [Vehiculos] DROP CONSTRAINT [' + @var1 + '];');
ALTER TABLE [Vehiculos] ALTER COLUMN [MarcaId] int NULL;
GO

ALTER TABLE [Vehiculos] ADD [MarcaManual] nvarchar(100) NULL;
GO

ALTER TABLE [Vehiculos] ADD [ModeloManual] nvarchar(100) NULL;
GO

CREATE TABLE [RepuestoModeloCompatible] (
    [RepuestoId] int NOT NULL,
    [ModeloId] int NOT NULL,
    CONSTRAINT [PK_RepuestoModeloCompatible] PRIMARY KEY ([RepuestoId], [ModeloId]),
    CONSTRAINT [FK_RepuestoModeloCompatible_Modelos_ModeloId] FOREIGN KEY ([ModeloId]) REFERENCES [Modelos] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_RepuestoModeloCompatible_Repuestos_RepuestoId] FOREIGN KEY ([RepuestoId]) REFERENCES [Repuestos] ([Id]) ON DELETE NO ACTION
);
GO

ALTER TABLE [Vehiculos] ADD CONSTRAINT [CK_Vehiculos_ReferenciaCatalogoManual] CHECK (([MarcaId] IS NOT NULL AND [MarcaManual] IS NULL AND (([ModeloId] IS NOT NULL AND [ModeloManual] IS NULL) OR ([ModeloId] IS NULL AND [ModeloManual] IS NOT NULL AND LEN(LTRIM(RTRIM([ModeloManual]))) > 0))) OR ([MarcaId] IS NULL AND [ModeloId] IS NULL AND [MarcaManual] IS NOT NULL AND LEN(LTRIM(RTRIM([MarcaManual]))) > 0 AND [ModeloManual] IS NOT NULL AND LEN(LTRIM(RTRIM([ModeloManual]))) > 0));
GO

CREATE INDEX [IX_RepuestoModeloCompatible_ModeloId] ON [RepuestoModeloCompatible] ([ModeloId]);
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261120023415_ExcepcionesVehiculoCompatibilidadRepuestos', N'8.0.2');
GO

COMMIT;
GO
