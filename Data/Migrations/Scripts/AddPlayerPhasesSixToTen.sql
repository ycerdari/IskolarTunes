-- For the selected IskolarTunes database after AddSongStorytelling.
-- Back up first. Check the account's default schema is dbo before running EF-generated SQL.
SET XACT_ABORT ON;
IF SCHEMA_NAME() <> N'dbo'
    THROW 50000, 'Use an account with dbo as its default schema.', 1;
IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
    THROW 50001, 'Select an existing IskolarTunes database.', 1;
IF NOT EXISTS (SELECT 1 FROM [dbo].[__EFMigrationsHistory] WHERE [MigrationId] = N'20261208133532_AddSongStorytelling')
    THROW 50002, 'The AddSongStorytelling prerequisite is missing.', 1;

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213095313_AddPlayerPhasesSixToTen'
)
BEGIN
    CREATE TABLE [Lyrics] (
        [TrackId] int NOT NULL,
        [Revision] uniqueidentifier NOT NULL,
        [InstrumentalId] int NULL,
        [InstrumentalVersion] nvarchar(max) NULL,
        [AllowOffline] bit NOT NULL,
        [AudioVersion] nvarchar(max) NOT NULL,
        [Text] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_Lyrics] PRIMARY KEY ([TrackId]),
        CONSTRAINT [FK_Lyrics_Tracks_TrackId] FOREIGN KEY ([TrackId]) REFERENCES [Tracks] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213095313_AddPlayerPhasesSixToTen'
)
BEGIN
    CREATE TABLE [PlaybackBookmarks] (
        [UserId] nvarchar(450) NOT NULL,
        [Revision] uniqueidentifier NOT NULL,
        [Queue] nvarchar(800) NOT NULL,
        [TrackId] int NOT NULL,
        [Seconds] float NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_PlaybackBookmarks] PRIMARY KEY ([UserId]),
        CONSTRAINT [FK_PlaybackBookmarks_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213095313_AddPlayerPhasesSixToTen'
)
BEGIN
    CREATE TABLE [PlaylistGuests] (
        [Id] int NOT NULL IDENTITY,
        [PlaylistId] int NOT NULL,
        [UserId] nvarchar(450) NULL,
        [CanEdit] bit NOT NULL,
        [InviteHash] nvarchar(64) NULL,
        [ExpiresAt] datetime2 NOT NULL,
        CONSTRAINT [PK_PlaylistGuests] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PlaylistGuests_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]),
        CONSTRAINT [FK_PlaylistGuests_Playlists_PlaylistId] FOREIGN KEY ([PlaylistId]) REFERENCES [Playlists] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213095313_AddPlayerPhasesSixToTen'
)
BEGIN
    CREATE TABLE [SmartMixes] (
        [Id] int NOT NULL IDENTITY,
        [OwnerId] nvarchar(450) NOT NULL,
        [Name] nvarchar(40) NULL,
        [Genre] nvarchar(100) NULL,
        [Artist] nvarchar(100) NULL,
        [College] nvarchar(10) NULL,
        [From] date NULL,
        [Until] date NULL,
        [Unplayed] bit NOT NULL,
        [Revision] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_SmartMixes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_SmartMixes_AspNetUsers_OwnerId] FOREIGN KEY ([OwnerId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213095313_AddPlayerPhasesSixToTen'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_PlaylistGuests_InviteHash] ON [PlaylistGuests] ([InviteHash]) WHERE [InviteHash] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213095313_AddPlayerPhasesSixToTen'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_PlaylistGuests_PlaylistId_UserId] ON [PlaylistGuests] ([PlaylistId], [UserId]) WHERE [UserId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213095313_AddPlayerPhasesSixToTen'
)
BEGIN
    CREATE INDEX [IX_PlaylistGuests_UserId] ON [PlaylistGuests] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213095313_AddPlayerPhasesSixToTen'
)
BEGIN
    CREATE INDEX [IX_SmartMixes_OwnerId] ON [SmartMixes] ([OwnerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213095313_AddPlayerPhasesSixToTen'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261213095313_AddPlayerPhasesSixToTen', N'11.0.1');
END;

COMMIT;
GO
