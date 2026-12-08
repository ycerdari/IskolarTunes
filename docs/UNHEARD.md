# Unheard — Fair Rotation (feature/fair-rotation)

## Apply

Base: IskolarTunes v2 + UI v2 changes + campus-soundscape source patch. Start from the reviewed integration branch after Campus Soundscape is merged, or branch from Campus Soundscape if your team intentionally wants a stacked pull request. Commit your current work first. No new EF entity, property, migration, or settings key is needed. If the campus migration is still pending, apply it to the existing development database before runtime testing. Do not generate a second migration for Unheard.

Use the accompanying patch from the repository root (`git apply --check fair-rotation.patch`, then `git apply fair-rotation.patch`) or copy the changed files only, preserving directory structure. Do not overwrite files that have unrelated local changes; review/merge conflicts manually. No migration files, secrets, media uploads or build output are included.

## Experience

- Discover and Browse link to `/unheard`; authentication required. The page plays the selected public track in a native browser audio element without title, cover, artist or counts in the page markup. The regular dock is paused while blind audio plays, and blind audio stops when the dock starts or the page changes via partial navigation.
- Genre and college filters use the current public catalogue. Own tracks are excluded from blind discovery. Reveal loads the exact public track, displays title, artist, college and cover (if available), and lets the listener play through the existing dock or open Track Details to like/save. No reveal counter or preview plays are recorded. Native playback follows browser codec support. Track IDs and embedded audio metadata are not anonymized at the protocol level; this is an interface-level blind experience, not a security feature.
- The existing Playback `fair` preference now affects Discover (5 songs) and Tracks/Trending (20 songs), not Spotlight or Charts. Off retains normal trending. Unheard is available regardless of preference. No popularity ranking is shown in the fair list. Other charts remain unchanged.

## Selection

PublicTracks() excludes drafts, unlisted, removed tracks/releases, unapproved and suspended/archived artists. Group by uploader; choose lowest lifetime PlayCount, then most recent UploadedAt, then Id. Interleave colleges using artist ID ordering within each. Shift the start index every UTC day (five positions for larger catalogues, one for up to five artists), take at most 20. Discover takes the first five. Stable catalogues cycle every artist through the Discover window, including zero-play artists. College interleaving is best effort, not an equal-college quota. Artist selection is deterministic for a given catalogue and date. Publishing, moderation and changes in counts may change the selection mid-day. Reveal uses the requested exact eligible ID even if it is no longer in the current rotation. No per-user exposure ledger or guarantee of equal play counts. The ranking loads lightweight candidate metadata into memory; revisit with SQL-side ranking if the catalogue grows large.

## Verify locally

1. `dotnet build` and `dotnet test tests/IskolarTunes.Tests/IskolarTunes.Tests.csproj`.
2. `node --test tests/*.test.js` (30 tests passed in the packaging environment).
3. Login; open Discover > Unheard and Browse > Unheard. Confirm guests cannot use the route or blind audio endpoint.
4. Test zero-play songs, multiple tracks by the same artist, mixed colleges, filters, no-match empty state, single-track state, and next/reveal controls. Verify original track identity after reveal. Inspect initial HTML for no artist/title/cover of the mystery track.
5. Confirm draft/unlisted/removed/suspended/unapproved tracks do not appear or stream from `/media/unheard/{id}`. Verify normal streaming still works after reveal and no preview play is recorded. Try playing dock audio then blind audio and vice versa; test partial navigation while blind audio plays.
6. Toggle Settings > Playback > Fair Rotation on/off; Discover and Trending update, Spotlight and Charts remain unchanged. Verify 5/20 caps and one representative per artist. Test light/dark and narrow screens, keyboard navigation, and unavailable audio.

Build, xUnit, SQL Server, and browser runtime not verified in the packaging environment (no .NET SDK). JavaScript harness is simulated, not browser playback proof.
