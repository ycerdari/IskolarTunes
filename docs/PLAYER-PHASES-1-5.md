# IskolarTunes player review · Phases 1–5

The feature branch targets `develop`. Merge after review. No package, migration, connection string or database schema changes are required.

## What changed

| Phase | Listener experience |
| --- | --- |
| 1 · Playback | Resume on explicit Play, remember volume, mute and speed, follow the visible shuffle order, retry transient failures and skip unavailable tracks. Autoplay uses eligible songs outside the current queue when available. |
| 2 · Queues and playlists | Play next, append, filter, move, drag, select, remove, clear played songs, undo edits and save a queue. Copy or combine songs into an owned playlist, sort or reorder a playlist, and play a collection across pages. |
| 3 · Now Playing | Select the dock title to expand. Swipe across the artwork to change songs, double-tap a side to skip ten seconds, or use the buttons. Choose cover art, vinyl or a visualizer. The player includes speed, A–B looping, a sleep timer and technical details when available. |
| 4 · Browser media controls | Advertise playback state and handle system play, pause, stop, next, previous and seek commands in supporting browsers. Starting playback in another tab pauses the earlier tab. Changing settings in the separate Settings tab updates the player. |
| 5 · Library and search | Continue listening, pin collection links locally, see followed artists’ songs, most-played and unplayed tracks, and filter listening history. Page through Library, folders, Tracks and Search. Search includes featured artists and formats, typo suggestions and playlist actions. Trending and Fair Rotation can play directly. |

## Storage and access

- SQL Server remains the application database. SSMS 22 can inspect the existing tables. There is no SQL script or database update for this change.
- The player uses per-listener browser storage for the resume point, queue, pins and search history. Old shared browser keys are ignored to avoid assigning one listener’s activity to another account. Pins are shortcuts. Opening a pinned collection still checks the current listener’s access.
- Private sessions skip play logging, saved playback and new search history. The browser receives a generic media title during private playback. Browser history, cached media and operating system behavior remain outside the app’s control.
- New playlists created by the player start private. Bulk saves accept up to 10,000 track IDs. Owner checks, eligibility checks, a transaction and a comparison with the original visible order protect playlist edits. A stale reorder returns HTTP 409 and asks the editor to refresh.
- Listening history counts recorded plays, not every Play click. The existing 30-second threshold and server rules still apply. Removing an entry updates history-based summaries and weekly charts. The lifetime track count stays unchanged. Records from the last hour remain protected because play deduplication and hourly limits depend on them. Clearing older history requires confirmation and covers the listener’s older records across filters.
- Media Session, device disconnection detection, output volume and background play depend on browser and operating system support. The player does not request microphone access. Closing a tab or suspending the browser can stop playback.

## Review checklist

Run the following from the repository root with the project’s .NET 11 SDK and Node.js.

```sh
dotnet build IskolarTunes.slnx
dotnet test tests/IskolarTunes.Tests
node --test tests/*.test.js
```

Use a disposable development account and SQL Server test database for the manual checks. Avoid running History removal or playlist edits against real listening data during review.

1. Play a song, seek, pause, reload, then press Play. Check the saved position. Switch to a different listener and verify that the queue and recent searches are separate.
2. Play a playlist with more than 60 songs. Compare Next and Previous with the visible queue in shuffle mode. Remove a song, undo and save the selection as a new private playlist.
3. Open the same playlist in two tabs. Save a different order in the first, then try to save the second. Check the warning and verify that the first order survived. Test private playlist access as a second account.
4. On a phone, open Now Playing, use the transport controls, change speed, set a loop and stop at end of song. Try the lock screen, headset controls, Bluetooth disconnection and an incoming call. Confirm private playback hides song details where supported.
5. Check page two under Library, Search and Tracks. Test a folder with more than 60 choices. Try an explicit song with the explicit setting off. Confirm History filters and cancel a removal before testing removal with a disposable older play.

## Validation boundaries

Automated tests and a Debug build ran in the cloud workspace. Browser checks used Chromium and a separate SQLite copy with synthetic songs and playlists. A separate EF Core check generated SQL with the SQL Server provider while suppressing connection attempts. A live SQL Server run and physical-device checks remain for integration review. The baseline NuGet warnings, test analyzer warning and ImageSharp Release license requirement are unchanged.
