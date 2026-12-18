# Branch 04 — Isko Music Passport

Branch: `feature/music-passport` | Base: supplied IskolarTunes v2 + UI v2 changes, **without** branches 01–03.

## Scope

- `/music-passport` is authenticated and private, using the current account's existing `TrackPlays`.
- One stamp for each of `Colleges.Filters` (the named PUP units available on the artist application); no stamp for Other. Existing recorded eligible plays count. Repeated plays count once per track; artist counts are distinct. Own tracks, nonpublic tracks, and unavailable or unapproved artists are excluded by the existing PublicTracks policy. Progress can change if the catalogue or eligibility changes; it is not a permanent award record.
- Discover suggestions use the existing player; the first choice is an unrecorded track, then low play count, newest upload and track ID. At most one suggestion per college. No extra play tracking or incentives to repeatedly stream. Existing private session behavior remains unchanged. The passport shows the last recorded history; reload after a new play (normally recorded after 30 seconds by the player). No public leaderboard, sharing, streaks or external services.
- No DB schema change, EF migration, new package or prior feature dependency. The query uses existing tables only; ensure base migrations are already applied.

## Shared feature navigation

`Views/Shared/_FeatureNavigation.cshtml` is the only feature registry. It uses MVC action descriptors and `Url.Action` for actual links. Controllers must expose an `Index` action, and new controllers must use the names in the registry or update the entry there. Branches not present are listed as Coming soon, not linked. Names/controller choices for 05–10 are reserved; their actual implementation will follow later. Bootstrap supplies dropdown keyboard and dismissal behavior. On compact widths the desktop button is icon-only (accessible label retained); on mobile it appears inside the existing hamburger navigation.

The layout needs exactly two additions: the feature-navigation CSS link after site.css and the `_FeatureNavigation` partial immediately before themeToggle inside it-actions. The separate `feature-navigation.patch` may be used to install just the shared dropdown on another branch. It is already included in the full music-passport patch: don't apply both. Prefer `git apply --check` over replacing the full shared layout. When merging independent branches, retain both additions along with every feature's existing CSS imports and other changes. Do not overwrite the full Home/Discover or Browse views from another branch. All ten entries become live only after their controllers are integrated.

## Install on independent branch

1. Commit/finish your current work; switch to `develop`; pull updates; create and check out `feature/music-passport`.
2. Extract the ZIP outside the repository. Copy its patch into your repo root temporarily (do not commit it), or reference the full path. Run `git apply --check <path-to-music-passport.patch>` and then `git apply <path-to-music-passport.patch>`. If check fails, manually merge the two layout additions and copy new files; do not force an overwrite.
3. Build and run. No Add-Migration or Update-Database for this branch unless your original baseline itself needs migrations.
4. Test with a listener who has existing plays, then another listener with none, private session, repeated plays, draft/unlisted tracks, own tracks, and a college without tracks. Confirm only installed features are linked in dropdown and no horizontal overflow. Verify logged-out access redirects to sign-in, and page navigation does not restart playback. Test narrow/wide viewports and both themes.
5. Run `node --test tests/*.test.js` and `dotnet test tests/IskolarTunes.Tests/IskolarTunes.Tests.csproj` locally. Review changed files; commit `feat: add Isko Music Passport and shared feature navigation`.

## Verification limitations

JavaScript regression suite passed on the supplied baseline with the new files. The C# tests are supplied but not run here because no .NET SDK is available. SQL translation, Razor compilation, and browser behavior need local verification. No remote repository was edited.
