BEGIN TRANSACTION;
GO

DROP TABLE [IdentidadesExternas];
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261211235813_RetirarIdentidadesExternasGoogle', N'8.0.2');
GO

COMMIT;
GO
