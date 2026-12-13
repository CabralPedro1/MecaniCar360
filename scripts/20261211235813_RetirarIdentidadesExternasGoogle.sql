SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF EXISTS (
    SELECT 1
    FROM [IdentidadesExternas] AS e WITH (HOLDLOCK)
    JOIN [Usuarios] AS u WITH (HOLDLOCK) ON u.[Id] = e.[UsuarioId]
    WHERE u.[PasswordHash] IS NULL
       OR DATALENGTH(u.[PasswordHash]) <> 120
       OR u.[PasswordHash] COLLATE Latin1_General_100_BIN2 NOT LIKE N'$2[aby]$[0-9][0-9]$%'
       OR SUBSTRING(u.[PasswordHash], 5, 2) NOT BETWEEN N'04' AND N'31'
       OR SUBSTRING(u.[PasswordHash], 8, 53) COLLATE Latin1_General_100_BIN2 LIKE N'%[^./A-Za-z0-9]%'
       OR NOT EXISTS (
           SELECT 1
           FROM [InvitacionesCliente] AS i WITH (HOLDLOCK)
           WHERE i.[PersonaId] = u.[PersonaId]
             AND i.[EmailDestino] = u.[EmailLogin]
             AND i.[FechaConsumida] IS NOT NULL
       )
)
    THROW 51001, N'Retiro de Google bloqueado. Verifique la credencial local y la invitación consumida para el correo actual de cada cuenta vinculada.', 1;

DROP TABLE [IdentidadesExternas];

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261211235813_RetirarIdentidadesExternasGoogle', N'8.0.2');

COMMIT;
GO
