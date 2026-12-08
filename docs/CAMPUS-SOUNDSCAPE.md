# Himig ng Iskolar — feature/campus-soundscape

Status: source implementation prepared against the supplied IskolarTunes v2 ZIP with the UI v2 patch overlaid. Not merged or pushed. .NET compilation, SQL migration and browser testing are pending. No new API keys or dependencies.

## Scope
- Authenticated listeners open Discover > Explore campus music or Browse > Himig ng Iskolar.
- Five curated, schematic stops: Main Building, Freedom Park, Lagoon, Oval, Linear Park. This is an illustrated thematic route, not a geospatial map. Stop names and order are proposed; validate with the team.
- A stop displays counts, up to 24 tracks per page and the artist's own story. Empty stops remain visible. The existing player receives a queue of songs on the current page; navigation uses the existing partial-page system.
- Artist Studio > My tracks > Add/Edit campus story. One optional landmark per owned track, required nonblank story (max 500 characters) if associated. None clears both fields. No automatic association or fabricated demo stories. Pending artists can edit their own drafts, but these cannot appear publicly.
- The feature uses `PublicTracks()` for both counts and results, excluding drafts, unlisted tracks, admin-removed tracks/releases, unapproved, suspended and archived artists. Existing track moderation and audio authorization remain in force. Stories render as escaped text. The form uses antiforgery protection and existing Studio ownership checks. There is no separate story moderation workflow in this MVP.
- Existing music remains unassociated until artists opt in. No location permission, live GPS or third-party map.

## Files and database
`Track.CampusLandmarkCode` (nullable string, max 32) and `Track.CampusStory` (nullable string, max 500) are convention-mapped by the existing `DbSet<Track>`. No existing migration or snapshot is edited. Following ROADMAP section 5, generate a new migration locally using the project's working .NET 11 SDK / EF tools; review it before applying. Expected change: only two nullable columns on Tracks. If other schema differences appear, stop and reconcile the existing migration history first.

## Installation
1. Commit/stash your changes. On your real repo, update develop and review relevant unmerged fixes per ROADMAP section 6. Ensure the UI v2 changes are already present in the baseline before applying the branch patch. The patch was built from the supplied archives, not verified against current remote develop.
2. Create `feature/campus-soundscape` from that baseline.
3. `git apply --check <path-to-campus-soundscape.patch>` then `git apply <path-to-campus-soundscape.patch>`. Alternatively copy only the changed files in the ZIP to their matching locations; do not replace a newer divergent file blindly.
4. With the correct startup project and DefaultConnection configured through user secrets, in Visual Studio Package Manager Console: `Add-Migration AddCampusSoundscape`, inspect the generated migration, then `Update-Database`. CLI alternative from project root: `dotnet ef migrations add AddCampusSoundscape --output-dir Data/Migrations`, inspect, then `dotnet ef database update`. Back up the development database first. The app requires the migration before querying Tracks.
5. `dotnet build IskolarTunes.csproj`, `dotnet test tests/IskolarTunes.Tests/IskolarTunes.Tests.csproj`, `node --test tests/*.test.js`, then run the app.
6. Only commit and open a PR into develop after checks pass. The branch is not complete until reviewed and merged.

## Acceptance checklist
- Sign in as listener; discover campus page from Home and Browse. Click each stop; check counts, correct stories, paging, selected state, empty states, dark/light and narrow mobile layout.
- Sign in as approved artist; assign Lagoon to an owned public track, write a story, save; verify on listener page and play through dock. Edit, then remove it; counts update. Existing upload/edit/play still work.
- As an artist, request another artist's track ID for both GET and POST (with valid antiforgery token); expect NotFound and no write. Listener cannot access Studio; missing antiforgery token is rejected. Unknown landmark and blank story are rejected; >500 characters rejected; HTML rendered as text. Pending/draft/unlisted/removed tracks and archived/suspended artists never appear in counts or lists.
- Check that page navigation/back/forward do not reset current playback; clicking a track queues the current page's songs. No fabricated stories in production or demo data.
- Run `CampusSoundscapeTests` (validation and query cases) and existing .NET tests. The 29 existing JS tests passed in the packaging environment; new C# tests are supplied but have not run there.

## Next branches (not implemented)
1. Fair Rotation / Unheard
2. Campus Pulse
3. Music Passport
4. Dedication Capsule
