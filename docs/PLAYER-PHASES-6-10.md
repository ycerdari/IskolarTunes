# IskolarTunes player · Phases 6–10

The single branch `feature/player-phases-6-10` targets `develop`. Deploy the complete branch together. The first four commits introduce features that depend on the migration included with Phase 10. The person who requested the work handles the merge.

## Visual Studio Community and SQL Server

1. Open `IskolarTunes.slnx` on the feature branch and build in Debug with the .NET 11 SDK. Keep the existing user secrets. No connection string, password, package or solution change is included.
2. Review the single EF migration `20261213095313_AddPlayerPhasesSixToTen`. It creates `Lyrics`, `SmartMixes`, `PlaybackBookmarks` and `PlaylistGuests`, plus their keys, foreign keys and indexes. Existing tracks, playlists and media stay in place. The migration and model snapshot are included. Running Add-Migration again would create an extra migration.
3. Back up the intended database. Test on a restored copy first. In SSMS 22 connect to the same SQL Server instance used for the test connection, select the **copy** in the database dropdown and run this read-only check.

```sql
SELECT @@SERVERNAME AS [ServerName], DB_NAME() AS [DatabaseName], SCHEMA_NAME() AS [DefaultSchema];
SELECT [MigrationId] FROM [dbo].[__EFMigrationsHistory] ORDER BY [MigrationId] DESC;
```

4. Check for `20261208133532_AddSongStorytelling`. If it is missing, the copy needs earlier migrations first. If another developer has added a migration after this prerequisite, reconcile the EF snapshot and review the order before applying this branch. If `20261213095313_AddPlayerPhasesSixToTen` is already recorded, skip the upgrade.
5. Choose one upgrade path. In SSMS 22 open [AddPlayerPhasesSixToTen.sql](../Data/Migrations/Scripts/AddPlayerPhasesSixToTen.sql) and verify the selected database again. Review the whole file before using Execute. The script requires the dbo default schema and previous migration. It checks migration history and runs in a transaction. Alternatively, in Visual Studio Package Manager Console, with IskolarTunes set as startup and default project and EF targeting the test database, use `Update-Database AddPlayerPhasesSixToTen -Context ApplicationDbContext`. The design-time factory reads `ISKOLARTUNES_DESIGNTIME_CONNECTION` and falls back to a deliberately invalid address. Confirm that it points at the copy before using EF.
6. Check the history again, then check the four tables. Point your local development session at the upgraded copy before running the app. Coordinate any shared deployment with the team.

```sql
SELECT [name] FROM sys.tables WHERE [schema_id] = SCHEMA_ID('dbo')
AND [name] IN ('Lyrics','SmartMixes','PlaybackBookmarks','PlaylistGuests');
```

For rollback, stop the updated app and revert the application version first. The four added tables can stay in place for investigation. The migration's Down method drops all four tables and their data. Back up any new work before considering a database rollback. Never edit an already deployed migration.

## What to try

### Phase 6 · Artist lyrics and sound

- An approved artist opens **Studio → My tracks → Lyrics**. Paste text or choose a UTF-8 TXT or LRC file. Use one increasing cue per line, such as `[00:01.50] First line`. Preview, seek and save. The limits are 32,000 characters, 500 nonblank lines and 500 characters per line. Save a blank sheet to remove lyrics. Replacing audio requires reviewing and saving the sheet again.
- Expand Now Playing, open **Lyrics and karaoke**, seek by line, try the offset, pause following, or switch to plain text. Verify another artist cannot edit the sheet.
- Choose **Settings → Audio quality → Custom**, adjust bass, midrange and treble, then reset. Effects require Web Audio. Existing presets and original playback remain available.
- Data saver prefers a 96 kbps MP3 for subsequent songs. Generation is optional. To enable it on a development host, set `Playback__FfmpegPath` to the absolute path of a trusted, updated FFmpeg executable with libmp3lame. Run with limited permissions and sufficient disk space. The background worker checks private uploads at startup and every ten minutes. It skips low-bitrate sources and recordings longer than one hour. It writes to `PrivateUploads/variants`. Test seeking and removal on a copy. Original audio is the fallback.

### Phase 7 · Smart mixes

In **Library → Smart mixes**, preview and save a named rule by genre, artist, college, upload dates or unplayed status. Reopen it to refresh the picks. A saved playlist copy remains fixed. Up to 30 songs rotate across artists from a pool of up to 600 public songs. Check a new account, a listener with likes and follows, and a private session. Private sessions ignore history, likes, follows and the unplayed filter.

### Phase 8 · On this device

- **Library → On this device** opens a separate local player. Choose audio files, seek, skip and clear the queue. They stay on the device and never count as catalog plays. Local selections disappear when leaving the page. A narrowly scoped service worker caches only four static assets under `/device/`. The CSP allows blob media on that path only. Use HTTPS or localhost for offline startup.
- Hosted offline saves are outside the v1 default. Keep `Playback__AllowOffline` off unless approved for deployment. Testing requires enabling the flag, an artist's explicit per-recording permission and a public track allowed for the listener. Save from expanded Now Playing and open **On this device** in the same tab. Test disconnected playback, removal, quota failure, sign-out and a revoked permission on reconnect.
- Saves use browser storage and a tab-scoped AES-GCM key. Availability is limited to 24 hours and the browser session. Browser eviction, storage restrictions and closing the tab can invalidate a save earlier. Reconnection rechecks eligibility. A disconnected device cannot learn of a takedown immediately. This is a convenience cache, with no DRM guarantee. No identity pages or private API responses go into the offline shell.

### Phase 9 · Sing-along mode

Use a timed line like `[00:03.00] {Am} First line` to supply chords. Choose another public upload of the same artist and duration as the instrumental, then verify the recordings align. Only the first 60 matching uploads are offered. Try **Sing along**, the count-in before the first cue, instrumental switching, A–B repeat, and the bars, wave and ring visualizers. Verify reduced motion and a missing backing track. Chords and backing audio are artist-provided. Automated chord estimation and vocal separation are deferred pending a local processing and rights review. No recordings are sent to external services.

### Phase 10 · Resume and collaboration

- In **Library → Listen together**, save a queue, then refresh and choose **Continue** on another device. Saving is explicit. It stores a position and up to 60 eligible public track IDs. Try saving from a stale device, then refresh or forget the bookmark. Check private sessions and different explicit-content preferences.
- From **Manage playlist → Manage access**, create a viewer or editor invitation. Send its code privately. A recipient accepts it on **Listen together**. The code works once for 24 hours. Editors can add, remove and reorder songs. Only owners manage permissions, playlist details and deletion. Test revocation while another tab still has the editor open. Public lists remain publicly viewable.
- A host can share a queue using a separate room code. Guests follow the host with three-second polling. Remain on the page. Rooms use one app process, expire after two hours or 45 seconds without a host update, and disappear on restart. Browser autoplay rules may require pressing Play. Playback can drift by a few seconds. End the room to revoke its code. These rooms are intended for a single-server pilot.

## Verification before merge

Run from Visual Studio Developer PowerShell in the repository root, one line at a time.

```powershell
git status
git fetch origin
git merge-tree --write-tree origin/develop HEAD
$LASTEXITCODE
dotnet build IskolarTunes.slnx
dotnet test tests/IskolarTunes.Tests
node --test tests/*.test.js
```

A clean merge simulation prints a tree hash and returns zero. Stop if it reports conflicts. Review new collaborator migrations even if Git reports a clean merge. The branch must pass an upgrade check against a SQL Server copy before deployment. Debug builds may show the project's existing ImageSharp licensing warning. Release requires a valid license.

Cloud validation used a disposable SQLite-backed application with sample accounts for browser checks and the SQL Server EF provider for migration generation and query translation. No live SQL Server upgrade or physical phone check was performed.
