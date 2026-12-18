# Soundtrack My Semester (Stop 08)

Independent branch `feature/semester-soundtrack` from original UI v2 `develop` baseline. Includes the shared persistent header and hamburger drawer between theme and profile. No other feature controllers or migrations required.

## Scope
- Signed-in users navigate to `/semester-soundtrack` from the drawer.
- Six activities map to existing GenreCatalog tags, with legacy and multi-genre metadata supported.
- 15, 30, 60 or 90 minutes; optional college filter from `Colleges.Filters`. All colleges is default.
- Select currently public, eligible tracks with known positive duration; exclude explicit-marked tracks. Genre labels do not guarantee audio characteristics or content.
- Greedy fitting prefers different artists, then lower play counts, then longer fitting tracks; up to 600 candidates per pool and 30 selected tracks. Optional fallback uses nonmatching genres under the same college and eligibility constraints, clearly labeled.
- A generated queue never exceeds the requested nominal track duration. It may be shorter; no guarantee of optimal packing. Repeat/shuffle/user actions affect actual playback. Not a study timer; no permanent playlist, listening history, or external AI service required.
- GET form with existing partial navigation; no saved preference or new database table. Existing player receives context IDs and per-track metadata.

## Local acceptance
1. Create branch from up-to-date develop; inspect overlaps with teammates' changes. Apply patch from repo root (`git apply --check semester-soundtrack.patch`, then `git apply semester-soundtrack.patch`) or copy the supplied folders. If drawer already integrated, merge shared files rather than reapplying blindly.
2. Build (`Ctrl+Shift+B`); run (`F5`). No Add-Migration or Update-Database for this feature.
3. Sign in, open drawer, generate each activity and duration. Check optional college filter, fallback disabled/enabled, unknown/too-long duration exclusion, empty results and displayed sum. Verify playback queue starts at first song, then individual songs, and no new track is added twice. Verify invalid query parameters, authorization, responsive theme and header.
4. Run `node --test tests/*.test.js` and `dotnet test tests/IskolarTunes.Tests/IskolarTunes.Tests.csproj` locally.

Commit: `feat: implement activity-based semester soundtracks`

Limitations: source prepared against supplied archives, not live remote develop. No .NET SDK available during preparation; C# tests, Razor and SQL execution require local verification.
