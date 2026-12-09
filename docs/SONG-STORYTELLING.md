# Behind the Himig — feature/song-storytelling

Independent from all nine other feature branches. Based on the supplied IskolarTunes v2 + UI v2 archives. The shared drawer and sticky listener header are included; reconcile identical shared UI changes if merging after other feature branches.

## Installation

Create `feature/song-storytelling` from `develop`. Review local changes before copying the `IskolarTunes/` folder contents into the project root (the directory containing `IskolarTunes.csproj`). Alternatively, run `git apply --check song-storytelling.patch` and `git apply song-storytelling.patch` from that root. Use either the file-copy method or the patch, not both.

Build. In Visual Studio Package Manager Console, select the IskolarTunes project and run `Add-Migration AddSongStorytelling`. Inspect the migration: against the original v2 baseline it should add SongStoryChapters with a unique (TrackId, StartSeconds) index and a cascading track FK. Do not replace existing migrations. Back up the development database. For the known LocalDB setup, set `$env:ISKOLARTUNES_DESIGNTIME_CONNECTION = "Server=(localdb)\MSSQLLocalDB;Database=IskolarTunesDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True"` then `Update-Database`. Prefer isolated development databases for independent schema branches and reconcile migration snapshots before merging. Build and run again.

## Workflows

- Listener: hamburger > Behind the Himig (`/behind-the-himig`) > Explore song story > Play / pause song. The latest chapter at or before the current playback position is highlighted. Use the existing docked player's seek bar. Chapters remain readable without playing audio.
- Approved artist: Artist Studio > My tracks > Manage song stories. Submit original commentary at a timestamp in seconds (0 through duration minus one). Up to 20 distinct timestamps per track, 80-character title and 500-character body. Delete a chapter and submit a replacement to revise. Draft/unlisted/explicit songs do not expose stories publicly.
- Administrator: Behind the Himig > Review song stories. Review pending chapters and approve or reject; use the Approved tab to remove a public story. Never approve private contact details, copied lyrics, or inappropriate content.

## Verification

Run `node --test tests/*.test.js`, `dotnet build`, `dotnet test tests/IskolarTunes.Tests/IskolarTunes.Tests.csproj`. Confirm timestamp boundaries, artist ownership, anti-forgery validation, duplicate timestamp protection, 20-chapter limit, admin review, publication filtering, existing player synchronization after seeking and switching tracks, partial navigation, export, hard deletion cascade, themes and mobile sticky header. No new external dependency.

## Decisions / limitations

The catalog shows up to 60 newest eligible tracks with approved chapters. Chapters are text only; images, automatic annotation generation, direct timestamp seeking and in-place chapter editing are not included. The existing player API now exposes its actual active audio position (including crossfades); the timeline highlights the active chapter without autoplaying or scrolling. No second audio element is introduced. Stories belong to tracks; deleting the track cascades to chapters and account export includes stories for currently owned, accessible tracks. Existing ownership transfer workflows transfer track-associated stories as well. Forms use normal page navigation and may interrupt playback. Moderation is human review, not automated content detection. No database migration was generated or executed here; C# and Razor compilation are unverified without the .NET SDK.
