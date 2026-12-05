-- Run against the intended IskolarTunes database after AddAdminPageManagement.
SET XACT_ABORT ON;
IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
    THROW 50001, 'Select an existing IskolarTunes database.', 1;
IF NOT EXISTS (SELECT 1 FROM [dbo].[__EFMigrationsHistory] WHERE [MigrationId] = N'20261201183208_AddAdminPageManagement')
    THROW 50002, 'The AddAdminPageManagement prerequisite is missing.', 1;

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204120011_AddFollows'
)
BEGIN
    CREATE TABLE [Follows] (
        [UserId] nvarchar(450) NOT NULL,
        [ArtistProfileId] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Follows] PRIMARY KEY ([UserId], [ArtistProfileId]),
        CONSTRAINT [FK_Follows_ArtistProfiles_ArtistProfileId] FOREIGN KEY ([ArtistProfileId]) REFERENCES [ArtistProfiles] ([Id]),
        CONSTRAINT [FK_Follows_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204120011_AddFollows'
)
BEGIN
    CREATE INDEX [IX_Follows_ArtistProfileId] ON [Follows] ([ArtistProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204120011_AddFollows'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261204120011_AddFollows', N'11.0.0');
END;

COMMIT;
GO
