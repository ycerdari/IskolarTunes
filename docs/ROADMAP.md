# IskolarTunes Build Roadmap and Working Agreement

Shared document for **Claude** (planning and review, in chat) and **GitHub Copilot** (implementation, in Visual Studio).
Snapshot of `develop` at `ee15634`, verified **2026-11-30**. Keep this file up to date: tick a branch when its spec is complete on `develop`.

---

## 1. How to use this file

1. Save it in the repo as `docs/ROADMAP.md` on `develop`.
2. In Copilot Chat, point to it: `Implement branch feature/track-metadata from #file:docs/ROADMAP.md and follow section 5.`
3. Add one line to `.github/copilot-instructions.md`: `Read docs/ROADMAP.md before generating code. Follow its conventions (section 5) and do not add features that are not in it.`
4. Work **one branch at a time**. Each branch has its own spec in section 8. Do not build things from other branches.
5. If something is missing or unclear, choose the simplest option and leave `// TODO(decision): ...` in the code. Do not invent features.
6. Paste errors or finished diffs back to Claude for review before merging.

**Who does what**

| Who | Job |
|---|---|
| Student | Decides scope, runs migrations, tests in the browser, merges |
| Claude | Plans each branch, writes prompts and specs, reviews code, explains errors |
| Copilot | Writes the code inside Visual Studio from the specs here |

---

## 2. Project snapshot

| Item | Value |
|---|---|
| Name | **IskolarTunes** (formerly **PUPlay**: old documents and mockups still say PUPlay) |
| What | A web music platform for PUP students and student artists: listener app, artist Studio, admin console |
| Course | ADET / COMP 019 final project, PUP Manila |
| Repo | https://github.com/ycerdari/IskolarTunes (work happens on `develop`; `master` is behind) |
| Stack | ASP.NET Core MVC with Razor views, C#, Entity Framework Core code-first, SQL Server, ASP.NET Core Identity, plain JavaScript and CSS |
| Target framework | as in `IskolarTunes.csproj` (`net11.0`, Nullable and ImplicitUsings on) |
| Design | "PUPlay UI Mockups" and "PUPlay Interactive Prototype" (claude.ai artifacts), logo pack in `wwwroot` |
| Brand | Maroon `#800000`, gold `#F2B705`, dark and light themes, Inter font, spinning vinyl, biyahe (jeepney) journey player, "Para kay..." dedication wall |

---

## 3. Source documents and which one wins

1. **This file** (branch specs) wins for scope and order.
2. **PUPlay FSD** (Functional Specifications Document): exact UI wording, behaviour, user stories (US-001 to US-098), settings catalogue.
3. **PUPlay Implementation Guide**: pseudocode and "vibe prompts". It was written for a fresh project, so **where it conflicts with the existing code, the existing code wins** (see section 4 and 5).
4. **Mockups**: visual reference only.

Rules for wording:
- Use the **exact text in quotes** from the FSD for labels, messages, empty states and errors.
- Replace the old name: **"PUPlay" becomes "IskolarTunes"** everywhere in UI text ("PUPlay Studio" becomes "IskolarTunes Studio", "PUPLAY SPOTLIGHT" becomes "ISKOLARTUNES SPOTLIGHT").
- Never copy the look, icons or wording of Spotify, Apple Music, YouTube Music or SoundCloud.

---

## 4. Current state of `develop`

### Already built
- **Accounts:** scaffolded Identity pages in `Areas/Identity/Pages/Account` (register, login, two-factor, recovery codes, forgot and reset password, email confirmation), lockout (5 tries, 15 minutes), rate limiting on auth pages, login alert emails (`LoginAlertService`), SMTP email sender, and Listener/Artist/Admin roles.
- **Artist accounts:** artist sign-in and registration, pending review, `ArtistProfile`, artist policies, and admin approval/rejection. Registration collects full name, stage name, college or department (including None/Other and a conditional custom-department field), and rights confirmation. Artist Studio and artist settings are integrated.
- **Track metadata:** `Genre`, `TrackGenre`, `Release`, track visibility and metadata columns, genre seeding/backfill, `TrackQueries.PublicTracks()`, and the multi-genre upload/edit form. The legacy `Track.Genre` remains for existing catalogue consumers until they are updated.
- **Tracks:** artist upload, edit and delete are managed in Studio; listener routes remain in `TracksController`. Audio and cover are served through `MediaController` (`media/audio/{id}`, `media/cover/{id}`), with search on `Tracks/Index`, likes (`TrackLike`, `ToggleLike`), play records (`TrackPlay`, `RecordPlay`, `Track.PlayCount`), Trending page and "Trending this week" on Home.
- **Playlists and Library:** playlist management, saved artists/releases, liked songs, folders and collections are available through the Library and collection pages.
- **Home and player:** spotlight hero, college chips, genre tiles, song shelf, trending, persistent playback and partial navigation.
- **Artist page:** `/artists/{id}` (`id` is the user id string).
- **Admin console:** pending artist review and track/dedication reports; content reporting is available from Settings > About > Copyright and takedown.
- **Seed data:** startup ensures roles and 44 genres; configured admin setup and Development-only demo artists, tracks, audio, listener and dedications are implemented. Notifications are not seeded because their model is not implemented.
- **External sign-in:** Google, GitHub and optional Microsoft authentication are configured only when credentials exist. Google and GitHub appear in listener and artist flows; Microsoft's button remains hidden. Provider credentials stay outside source control.
- **Settings:** `/settings` page replacing the old Identity Manage pages (those now redirect), a settings catalog (`Services/SettingsCatalog.cs`), `UserSettingsService`, profile fields and social links (`ProfileService`, `SocialLinkRules`), change password, linked-account management, sign out everywhere, export data, delete account, Filipino strings for the Settings page (`settings-i18n.js`).
- **Security:** global anti-forgery validation, security headers and a Content-Security-Policy in `Program.cs`.
- **Dedications** (done 2026-11-30): `Dedication`/`DedicationReport` models, `DedicationService`, `DedicationsController`, the wall on Home, composer and reader dialogs, rate limiting, link/word filtering, and Public/approved-artist checks for compose, display and creation. `allowded` gating and recipient notifications remain future work.
- **UI polish, part 1** (done 2026-11-30): fixed AJAX calls silently "succeeding" after session expiry (`session.js` + `redirect: 'manual'` in `likes.js`, `settings.js`, `dedications.js`), added a "Skip to main content" link to all three layouts, restyled the Tracks/Playlists Delete confirmation pages to match the app's own look.

**Configured local database, checked 2026-11-30:** migrations through `20261130083542_AddAdminConsole` are applied; `20261130104520_ExpandUserCollegeDepartment` is Pending. This is the configured local database only; do not assume another environment has the same migration state. No migration was applied during this roadmap update.

### Not built on `develop` yet (remaining work in section 7)
- Follows, notifications, listener profile page and catalogues page.
- Journey player and player panel.
- Explicit-content behavior and listening-activity behavior (the `expl` and `actv` settings remain "Coming soon").
- Full responsive/accessibility pass and final release walkthrough.

### Remote branch state
The 13 remote `fix/*` branches listed in section 6 are all merged into `develop` at this snapshot; there are no unmerged remote branches. Recheck before starting a branch because this state can change.

---

## 5. Conventions (do not break these)

**Code layout and naming**
- Namespaces `IskolarTunes.*`. `GlobalUsings.cs` has `global using IskolarTunes.Models;`.
- Folders: `Controllers`, `Data` (`ApplicationDbContext`, `Migrations`), `Models`, `ViewModels`, `Services`, `Views/<Controller>`, `Views/Shared`, `Areas/Identity/Pages/Account`, `wwwroot/css`, `wwwroot/js`.
- Keep controllers thin: business rules go in a service in `Services/`, registered with `AddScoped` in `Program.cs`. One view model per page in `ViewModels/`. One partial view (`_Name.cshtml`) per repeated UI block.
- Match existing entity style: int identity keys (users use string), owner columns named `OwnerId` / `UploaderId` / `UserId`, timestamps named `...At` (`UploadedAt`, `LikedAt`, `PlayedAt`, `CreatedAt`). Existing entities include `Track`, `Playlist`, `PlaylistTrack`, `TrackLike`, `TrackPlay`, `Genre`, `TrackGenre`, `Release`, `ArtistProfile`, `TakedownReport`, `UserSetting`, `UserSocialLink`, `ApplicationUser`, `Dedication`, and `DedicationReport`.
- Store all dates in UTC (`DateTime.UtcNow`). Show them in Asia/Manila time through one helper (`TimeHelper.ToManila`, and `TimeHelper.Ago` for "5m", "2h", "1d"). Create the helper in the first branch that needs it.
- List pages return at most 60 items per request. Counts read "1 song" / "n songs".

**Security (every branch)**
- Controllers use `[Authorize]`. Always filter by the signed-in user and check ownership of every record id that comes from the browser. Return 404 for records that are not theirs.
- `AutoValidateAntiforgeryTokenAttribute` is global: **every POST needs the token**. For AJAX, send it in the `RequestVerificationToken` header.
- Razor encodes output by default. **Never use `Html.Raw` on user text** (names, dedications, titles).
- AJAX actions return one JSON shape: `{ ok: true|false, message: "...", data: {...} }` with the correct HTTP status.
- Validate on the server first (DataAnnotations plus service checks). JavaScript only improves the experience.
- **Content-Security-Policy** in `Program.cs` allows scripts from `'self'` (inline allowed), styles from `'self'` and Google Fonts, images from `'self'` and `data:`, media from `'self'`, and form actions to `'self'`, `https://accounts.google.com`, and `https://github.com` for OAuth redirects. Do not add CDN scripts or remote images. If a branch truly needs a new source, change the policy in that branch only and say so in the PR.
- Secrets never go in code or `appsettings.json`: use user-secrets (connection string `DefaultConnection`, `Smtp`, OAuth keys, admin password). See `README.md`.
- **AJAX session expiry:** every authenticated `fetch()` must pass `{ redirect: 'manual' }` and check `window.itCheckSessionExpired(res)` first (see `wwwroot/js/session.js`, added in `feature/ui-polish-1`). Without this, an expired session looks like a successful request.

**Settings**
- Add or change settings in `Services/SettingsCatalog.cs` (key, section, label, description, default, `Live` or `Soon`). Read values with `UserSettingsService.GetAllAsync(userId)`. `SetAsync` rejects unknown keys and "Coming soon" settings.
- Settings that must take effect instantly in the browser are listed in `SettingsController.ClientKeys` (see the `Prefs` action and `wwwroot/js/prefs.js`).
- These keys already exist and are **waiting for features to read them**: `nrel`, `nded`, `ngig` (notifications), `anon`, `recv` (dedications — `anon` and the composer/wall are now live; `recv`/`nded` wait on `feature/notifications`), `allowded` and `pubplays` (artist), `libv`, `sort`, `favfirst` (library), `favpub`, `vis` (profile), `priv` (private session), `fair` (Fair Rotation), `autoplay`, `rep`, `xfade`, `gapless`, `norm`, `eq`, `mono`, `showpnl`, `keyson`, `announce` (player).

**Front end**
- Plain JavaScript, one file per feature in `wwwroot/js`. No frameworks. Do not duplicate logic that already exists in `site.js`, `likes.js`, `dedications.js` or `session.js`: extend or refactor it.
- Global styles in `site.css`; a feature with many styles gets its own file (like `settings.css`, `likes.css`, `dedications.css`). Class prefix `it-`. Reuse the existing colour variables before adding new ones.
- Accessibility: real `<button>`, `<a>`, `<label>`; accessible names on icon-only buttons; `aria-pressed` on toggles, `aria-expanded` on menu triggers, `role="dialog"`, `role="status"`, `role="alert"` as in the FSD section 8. Text contrast at least 4.5:1. Respect "Reduce motion" (`rmot` and `spin` already wired in `prefs.js`).

**Database**
- One migration per branch, named after the feature (for example `AddDedications`, already applied). **Never edit a migration that has already been applied or merged.**
- Copilot writes the entity and `DbContext` changes. The student runs `Add-Migration <Name>` and `Update-Database` in the Package Manager Console.
- Deleting a track must not delete dedications: they are hidden instead (`IsHidden = true`, via `DedicationService.HideForTrackAsync`, already wired into `TracksController.DeleteConfirmed`).

---

## 6. Git workflow

```
git switch develop
git pull
git switch -c feature/<name>
```

- Branch names: `feature/<name>` for features, `fix/<name>` for fixes. Always branch from the latest `develop`.
- Commit messages: short, imperative ("Add dedication composer dialog").
- Open a pull request into `develop`. Do not delete old branches.
- **Before starting a branch**, run `git branch -r --no-merged origin/develop` and merge or rebase any unmerged `fix/*` branch in the same area first:

| Area you are about to touch | Check these fix branches |
|---|---|
| Upload and track files | `upload-validation`, `upload-failure-cleanup`, `track-media-lifecycle` |
| Player and play counts | `play-count-integrity`, `client-reliability` |
| Likes | `like-concurrency` |
| Playlists and library | `playlist-concurrency` |
| Sign-in and accounts | `identity-lockout`, `identity-rate-limiting`, `account-deletion` |
| Settings and profile | `profile-save-validation` |
| CSP, fonts, deployment | `csp-font-loading`, `deployment-configuration` |

The A. Foundation branches are already merged; follow the remaining dependency-aware sequence in section 7. Before starting any branch, recheck remote branches and merge any unmerged same-area fixes first.

---

## 7. Roadmap overview

Priority comes from the FSD (Must, Should, Could). Cut Should and Could first if time runs short. `[~]` means the branch foundation is implemented or merged but its spec still has an identified follow-up; finish that work in the named downstream branch rather than recreating the branch.

| Done | Branch | Pri. | Depends on |
|---|---|---|---|
| [~] | `feature/track-metadata` (foundation merged; downstream consumers remain) | Must | none |
| [x] | `feature/artist-accounts` | Must | track-metadata |
| [~] | `feature/admin-console` (success alert differs from specified toast) | Must | artist-accounts |
| [ ] | `feature/admin-page` (user-defined expansion beyond FSD OI-14) | Should | admin-console, artist-accounts, track-metadata, library, collections, dedications |
| [x] | `feature/seed-data` | Must | track-metadata, artist-accounts |
| [x] | `feature/external-login` | Should | none |
| [x] | `feature/artist-studio` | Must | artist-accounts, track-metadata, upload-form-v2 |
| [x] | `feature/upload-form-v2` | Must | track-metadata, artist-accounts |
| [x] | `feature/artist-settings` (follow requests enforced by the follows branch) | Should | artist-studio |
| [x] | `feature/persistent-player` | Must | none |
| [x] | `feature/library` | Must | none (folders included) |
| [x] | `feature/search-results` | Must | track-metadata |
| [x] | `feature/collections` | Must | track-metadata |
| [~] | [`feature/player-phases-6-10`](PLAYER-PHASES-6-10.md) (lyrics, audio variants, smart mixes, local playback, karaoke, resume, collaborative playlists and listening rooms) | User request | player-phases-1-5 |
| [x] | [`feature/player-phases-1-5`](PLAYER-PHASES-1-5.md) (listener playback, queue, playlists, Now Playing, system media controls, library and history) | User request | persistent-player, library, collections, search-results |
| [x] | `feature/journey-player` | Should | persistent-player |
| [x] | `feature/follows` | Should | artist-accounts, artist-settings |
| [x] | `feature/catalogues` | Should | track-metadata, collections |
| [x] | `feature/dedications` | Should | track-metadata (allowded enforcement implemented in artist-settings) |
| [x] | `feature/notifications` | Should | follows, dedications |
| [ ] | `feature/listener-profile` | Should | follows |
| [ ] | `feature/explicit-content` | Should | track-metadata, upload-form-v2 |
| [ ] | `feature/listening-activity` | Could | persistent-player |
| [x] | `feature/ui-polish-1` (scoped) | Should | none |
| [x] | `feature/profile-account-admin-polish` ([user-directed improvements](PROFILE-ACCOUNT-ADMIN.md)) | User priority | listener-profile, admin-page, artist-studio |
| [ ] | `feature/ui-polish` (full) | Should | all features |
| [ ] | `feature/tests` | Should | all features |
| [~] | `feature/campus-soundscape` (source patch prepared; migration and runtime review pending) | User priority 1 | artist-studio, persistent-player, catalogues, UI v2 |
| [~] | `feature/fair-rotation` (Unheard source patch prepared; runtime review pending) | User priority 2 | persistent-player, track-metadata |
| [~] | `feature/campus-pulse` (source patch prepared; migration and runtime review pending) | User priority 3 | fair-rotation, track-metadata, artist-accounts |
| [ ] | `feature/music-passport` | User priority 4 | campus-soundscape, play-count integrity |
| [ ] | `feature/dedication-capsule` | User priority 5 | dedications, notifications |
| [ ] | `release/final` | Must | everything |

**Recommended next sequence from this snapshot:** the user-directed `feature/admin-page` is in progress after its dependencies (`admin-console`, `artist-accounts`, `track-metadata`, `library`, `collections`, and `dedications`). Afterward, complete `feature/follows` after artist settings so follow requests enforce `allowfollows`. The persistent player, library, search results, and collections are integrated. Then follow the explicit edges: `journey-player` after `persistent-player`; `catalogues` after `collections`; `notifications` after both `follows` and `dedications`; `listener-profile` after `follows`; `listening-activity` after `persistent-player` (and reuse Recents from collections). Do `ui-polish`, `tests`, and `release/final` after feature work.

---

## 8. Branch specs

Each spec lists the goal, data changes, routes and code, exact UI text, rules and "Done when". FSD references use the IDs in the FSD (SCR-nn, FS-xxx-nn, US-nnn). The Implementation Guide page ids are PG-nn.

### A. Foundation

#### `feature/track-metadata`
**Goal:** store the catalogue data the FSD needs so Browse, Search, Catalogues and the upload form can work. **FSD:** SCR-07, SCR-10. **Guide:** section 3.

**Status:** Foundation merged into `develop` (2026-11-30); migration `20261130071719_AddTrackMetadata` is applied to the configured local database. The create/edit form now uses `TrackGenre` and the five-genre service on `feature/upload-form-v2` (not yet merged). Existing catalogue consumers still use legacy `Track.Genre`; update them before retiring that field.

**Data**
- `Genre` (Id, Name unique). The 44 names are in FSD Appendix B.
- `TrackGenre` (TrackId, GenreId, CustomName), composite key. Maximum **5 genres per track**, enforced in the service, not only in the form. `CustomName` holds the typed text when the genre is "Others".
- `Release` (Id, OwnerId, Title max 80, ReleaseType, CustomTypeName max 40, Year, CreatedAt). `ReleaseType` enum has 14 values: Single, EP, Album, Mixtape, Compilation, LiveAlbum, Remix, SoundtrackScore, Demo, Cover, Instrumental, Karaoke, SpokenWord, Others.
- New columns on `Track`: `ReleaseId?`, `FeaturedArtists` (80), `College` (CCIS, CAL, CE, COC, Other), `Visibility` (Public = 0, Unlisted = 1, Draft = 2), `IsExplicit`, `DurationSeconds`, `FileFormat`, `OriginalFileName`, `RightsConfirmed`, `RightsConfirmedAt`, `FirstPublishedAt?`.
- Keep the old `Track.Genre` string for compatibility until all existing consumers have migrated to `TrackGenre`.
- Existing tracks must keep working: `Visibility = Public`, `College` copied from the uploader (else "Other"), `FirstPublishedAt = UploadedAt`.
- Indexes on Tracks: (Visibility, UploadedAt desc), (College), (UploaderId), (PlayCount desc).
- **Follow-up completed:** `DedicationService.GetComposeOptionsAsync`, `GetWallAsync`, details and `CreateAsync` now require a Public track from an Approved artist.

**Code**
- `Data/TrackQueries.cs` provides `PublicTracks()`, which checks both `Visibility == Public` and an Approved artist profile. Use it for listener-facing queries; any query that cannot compose the helper must enforce both predicates.

**Done when**
- The migration applies on a database that already has tracks, with no data lost.
- Home filters, Trending and Playlists still work and show the old tracks.

#### `feature/artist-accounts`
**Goal:** artists exist as a separate role and need admin approval before publishing. **FSD:** SCR-12, section 2.2. **Guide:** PG-13, section 2.5.

**Status:** Implemented and merged into `develop` (2026-11-30); the `AddArtistAccounts` migration is applied to the configured local database. The registration flow includes full name, stage name, college or department with None/Other and a conditional custom-department field, required rights confirmation, and Pending review. `ExpandUserCollegeDepartment` remains Pending in that database.

**Data and roles**
- Roles: `Listener`, `Artist`, `Admin`. New listener accounts get `Listener`; artist registration creates an account with both `Listener` and `Artist` roles.
- `ArtistProfile` (Id, UserId unique, StageName max 60 unique and case-insensitive, Status, IsVerified, CreatedAt). `Status` enum: Pending = 0, Approved = 1, Rejected = 2, Deactivated = 3. Reuse `ApplicationUser.Bio` and `UserSocialLink` instead of new bio and link columns.
- **Backfill:** every user who already has tracks becomes `Artist` with an `Approved` profile (StageName = `FullName`, add a suffix if it clashes), so existing uploads keep working.
- Policies in `Program.cs`: `AnyArtist` (role Artist) and `ApprovedArtist` (role Artist and profile Approved).

**Pages** (in `Areas/Identity/Pages/Account`, same card layout as the listener pages)
- `ArtistLogin`, `ArtistRegister`, `ArtistPending`, plus `Artists/Become` for a signed-in listener (no credentials asked again).
- Brand line "IskolarTunes Studio" with the label "FOR ARTISTS". Tabs "SIGN IN" and "NEW ARTIST".
- New artist form: Stage name, Full name, Email, Password, Confirm password, College or department (CCIS, CAL, CE, COC, None, Other); selecting Other reveals "Specify your college or department". Required checkbox "I only upload original music that I own the rights to." Button "Create artist account". Note: "New artist accounts are reviewed by an admin before you can publish."
- Pending page: heading "Your artist account is pending review", text "An admin will check your account before you can publish tracks. You can explore the Studio in the meantime.", primary button "Open Artist Studio".
- Link on the artist sign-in: "Not an artist? Listener log-in". The listener pages already link to artist sign-in per FSD FS-AUTH-04 and FS-AUTH-05 ("Are you an existing artist? Log in here", "Are you a new artist? Create an account here").

**Rules**
- Duplicate stage name: "That stage name is taken."
- After a successful artist sign-in: role Artist goes to `/studio`; otherwise sign out and show "This account is not an artist account. Use the listener log-in."
- All listener queries only include **Approved** artists. A **Pending** artist can save drafts only; publishing is blocked until an admin approves (FSD FS-UPL-10).
- Notify the admins when a new artist registers (once `feature/notifications` exists; until then `// TODO(notifications)`).

**Done when**
- A new artist appears as Pending, cannot publish, and an existing uploader still sees their tracks.

#### `feature/admin-console`
**Goal:** the minimum admin area required to run the app. **FSD:** OI-14. **Guide:** PG-16.

**Status:** Core moderation is implemented and merged into `develop` (2026-11-30); migration `AddAdminConsole` is applied to the configured local database. Admin views cover pending artist review and both track-takedown and dedication reports; Settings > About includes the track report form. The success feedback is currently an in-page status alert, while this spec says toast; verify the FSD requirement and close the presentation gap during `feature/ui-polish`.

**Data**
- `TakedownReport` (Id, ReporterUserId, TrackId, Reason, Status Open/ActionTaken/Dismissed, CreatedAt).
- `DedicationReport` already exists (from `feature/dedications`) and is included in the admin reports page.

**Routes** (all `[Authorize(Roles = "Admin")]`): `GET /admin/artists`, `GET /admin/reports`, `POST /admin/approve`, `POST /admin/reject` (with a short reason), `POST /admin/resolvereport`.
- Pending artists table: stage name, email, college, created date, buttons "Approve" and "Reject". Approve sets `Approved`.
- Reports table. "Take down" sets the track to `Draft` and marks the report `ActionTaken`; "Dismiss" marks it `Dismissed`.
- Add the "Report content" form to Settings > About > "Copyright and takedown" (track picker or link, reason, saves an Open report, then a toast).

**Done when**
- An admin approves a pending artist and that artist can then publish.
- A takedown hides the track from all listener queries.

#### `feature/admin-page`
**Goal:** extend the existing admin console to manage listener and artist accounts and user-generated content. **FSD:** Existing moderation remains governed by OI-14; the expanded management requirements are user-defined and have no FSD wording.

**Status:** Implementation is in progress on `feature/admin-page`, created from `develop` at `9f542d6` (2026-12-01). Account controls, content listing/search/edit/archive/restore, transactional ownership/history transfer, audit records, focused tests, and migration artifacts are present on this uncommitted branch. Build and automated regression checks pass; separate SQL Server migration validation and the Samsung Internet walkthrough remain.

**Database:** Migration `20261201183208_AddAdminPageManagement` and `Data/Migrations/Scripts/AddAdminPageManagement.sql` were generated for this branch. The script is guarded by `__EFMigrationsHistory` and was not applied to any database.

**Scope and data**
- Account list/search and detail views support suspension/reactivation, reversible archive/restore, and Listener/Artist role changes. Admin-role changes are excluded. Archived or suspended accounts cannot sign in, and their public content is hidden until reactivated/restored. Protect the current admin from self-lockout and prevent removal/archive of the last admin.
- Archive accounts instead of physically deleting Identity rows. Add explicit account state and soft-delete timestamps for tracks, releases, playlists, folders, and dedications; preserve linked history and allow admin restore. User suspension/archive hides owned public content without changing its prior visibility state.
- Admins can edit validated user-facing metadata and moderation state for tracks, releases, playlists, folders, and dedications. Audio files, credentials, rights-confirmation records, primary keys, and original creation timestamps are not editable through admin forms.
- An archived account's owned content and activity/history can be transferred to another active owner. Artist-owned tracks and releases require an existing or newly created Artist profile; new profiles remain Pending until approved. Preserve original timestamps and history, merge duplicate likes/saved items deterministically, and do not transfer credentials, security data, or personal settings.
- Retain the existing artist approval and report-resolution workflows and their FSD wording. Add management routes under `/admin/users` and `/admin/content`; all writes require anti-forgery validation, server-side validation, authorization, and transaction-safe ownership/activity transfer.
- Add one migration for the admin account/content state. Do not apply it automatically; provide a SQL script for review and execution in SSMS 22 when requested.

**Done when**
- Admins can search and manage accounts, preserve Admin-role protections, and restore archived accounts.
- Suspended and archived users cannot sign in and their public content is hidden; reactivation/restoration makes eligible content visible again.
- Admins can edit, soft-delete, restore, and transfer the specified content and history without losing timestamps, attribution, or report records.
- Listener and artist pages consistently exclude archived content and content owned by suspended or archived accounts.
- Automated tests cover role protections, archive/restore, metadata validation, soft-delete filtering, and transfer conflict handling; the app builds and existing behavior remains intact.

#### `feature/seed-data`
**Goal:** a repeatable database for demos and for the admin account. **Guide:** section 3.5.

**Status:** Implemented and merged into `develop` (2026-11-30); README setup instructions describe the secret-backed admin configuration and Development-only synthetic fixtures.
- Idempotent: check for existing rows before inserting. Roles and the 44 genres run in every environment. Sample content runs only in Development.
- Admin user from the `App:AdminEmail` setting with role Admin and Listener. The **password comes from user-secrets** (for example `Seed:AdminPassword`). If it is missing, skip creating the admin and log a warning. Never hard-code a password.
- Development sample data: 3 approved sample artists (CCIS, CAL, CE), 5 sample tracks with original or royalty-free audio, and a few dedications for a demo user. Seed sample notifications after `feature/notifications` adds its data model.
- Sample audio must be self-made or royalty-free, named after the tracks. **Never seed copyrighted songs.**

#### `feature/external-login`
**Goal:** Google, Microsoft, and GitHub external sign-in. **FSD:** FS-AUTH-06, US-014 (Should), with GitHub added by request.

**Status:** Implemented and merged into `develop` (2026-11-30). Google and GitHub flows are enabled when configured; Microsoft remains optionally configured with its button hidden. Credentials stay in User Secrets or deployment secrets.
- Register each provider only when both client credentials exist in configuration; keep all credentials in User Secrets or deployment secrets. Google and Microsoft use their ASP.NET Core authentication packages; GitHub uses the OAuth handler and its `user:email` API to obtain a verified email.
- Register callback paths `/signin-google`, `/signin-microsoft`, and `/signin-github` with each provider.
- Listener external sign-up creates a Listener account and uses the provider display name. Artist external sign-up collects full name, stage name, college/department, and rights confirmation, then creates a pending Artist profile. Artist sign-in supports already-linked external accounts only.
- Show Google and GitHub on all listener and artist sign-in/sign-up forms; clearly disable providers without credentials. Microsoft OAuth may remain configured but its button is currently hidden by request. If a provider fails or is cancelled, return to the appropriate page with an error. Buttons use the FSD text "Or sign in with" / "Or sign up with". No Apple sign-in.
- Settings > Security linked accounts: removing the only external login is refused unless a password has been set: "Add a password first."
- The CSP `form-action` permits same-origin form submission plus redirects to Google's `https://accounts.google.com` and GitHub's `https://github.com` OAuth authorization origins. Do not broaden this allowlist without a provider requirement.

### B. Artist side

#### `feature/artist-studio`
**Goal:** the artist workspace. **FSD:** SCR-13 (FS-STU-01 to FS-STU-10). **Guide:** PG-14.

**Status:** Implemented on `develop`. Follower notifications remain for the later notifications work.

- `StudioController` with `[Authorize(Policy = "AnyArtist")]`, layout `_StudioLayout.cshtml` with a 250 px sidebar: logo, "IskolarTunes Studio", "FOR ARTISTS", account status ("Approved artist" or "Pending review"), nav Dashboard, Upload, My tracks, Browse preview, links "Artist settings" and "Listener view", and at the bottom the theme button and "Log out".
- Routes: `GET /studio`, `/studio/tracks`, `/studio/preview`, `POST /studio/togglevisibility`, `/studio/delete`.
- **Dashboard:** "Welcome back, {stage name}", "Here is how your music is doing.", button "Upload a track". Four tiles: Tracks, Public, Total plays (thousands separators), Followers (0 until `feature/follows`). "Recent uploads" card (last three, with a "Manage tracks" pill) and "Activity" card.
- **My tracks:** "My tracks", count "n tracks", rows with cover, name, details, visibility tag, "n plays", the saved audio file name, format, duration and an in-page audio player, a toggle button ("Hide" for Public, which sets Draft; "Publish" otherwise) and "Delete" (accessible name "Delete {track name}", with a confirmation dialog). Empty state: "You haven't uploaded anything yet."
- **Browse preview:** "What listeners see. Public tracks appear here and in their search right away. Unlisted and draft tracks do not." Search field "Search the catalogue" (placeholder "Search songs, artists, genres"), library-styled cover rows, compact Play and "View track" buttons aligned on the right, and the artist's own rows tagged "Yours". Empty: "No songs match your search."
- **Pending banner:** "Your artist account is pending review. You can save drafts until an admin approves you." Publish controls are disabled.
- Every action loads the artist first and filters by their id; a track that is not theirs returns 404.
- Publishing: if `FirstPublishedAt` is null, set it and notify followers (once notifications exist). It prevents re-notifying every time an artist hides and republishes.
- Delete: in one transaction delete the track (cascade likes, playlist rows, plays), **hide its dedications** (reuse `DedicationService.HideForTrackAsync`, already written), then delete the audio file from disk.
- Move the artist-facing create, edit and delete out of `TracksController` into the Studio and redirect the old routes. `TracksController` keeps the listener side (index, details, trending, like, play).

#### `feature/upload-form-v2`
**Goal:** the full upload form. **FSD:** SCR-10 (FS-UPL-01 to FS-UPL-10). **Guide:** PG-11. Merge the upload fix branches first (section 6).

**Status:** Implemented on `develop`; the form creates and edits tracks with release and multi-genre metadata while retaining the legacy `Track.Genre` value for existing consumers.

- Page header "Upload a track" and "Share original music. Public tracks appear in Browse and Search right away."
- **Card 1, Audio file:** drop zone "Drag an audio file here or choose one", pill "Choose file", then a box with the selected or saved file name, "Format: EXT · Length: m:ss" ("Reading..." until known, "Unknown" if no extension), and an audio preview. Title is pre-filled from the file name.
- **Card 2, Details:** "Track title" (80, required), "Featured artists (optional)" (80, placeholder "Separate names with commas"), "Release type" (14 options, default Single; "Others" reveals "Specify release type (optional)" max 40, placeholder "e.g. Split EP"), required "Release or album title" (80), a checkbox to reveal existing releases filtered to the selected release type and owned by the signed-in artist, and no college selector (track college metadata comes from the artist profile). Visibility chips "Public", "Unlisted", "Draft" (default Public). Checkbox "Contains explicit lyrics".
- **Card 3, Genres:** "3. Genres", "Pick up to 5. n selected", 44 chips. A sixth pick shows "You can pick up to 5 genres." (role alert). "Others" reveals "Specify genre (optional)" max 40, placeholder "e.g. Kundiman"; saved as the typed text, or "Other" if blank.
- **Card 4, Rights:** required checkbox "I confirm I own or control the rights to this music, and it is not copied from anyone else." It cannot be turned off. Store `RightsConfirmed` and `RightsConfirmedAt`.
- **Buttons:** "Publish track" (Public), "Save as unlisted", "Save draft", and "Cancel". The label follows the visibility chip.
- **Server validation, in this exact order, all errors listed together in an alert card, fields keep their values, nothing is saved on error:**
  1. "Choose an audio file."
  2. "That file type is not supported. Use MP3, M4A, WAV, FLAC, AAC, OGG, OPUS, AIFF, WMA, RAW or another audio format."
  3. "That file is too large. The maximum size is {MaxMB} MB." (size from config `Uploads:MaxBytes`, see open decisions)
  4. "Add a track title."
  5. "Pick at least one genre." (or the 5-genre limit)
  6. "Confirm that you own the rights to this music."
- Accepted extensions: mp3, m4a, wav, flac, aac, ogg, oga, opus, aiff, aif, wma, raw, pcm, alac, ape, amr (or an audio MIME type). Read the real file with **TagLibSharp** to confirm it is audio and to get the duration (fallback 180 seconds). Save under a **GUID file name**, never the user's name. Keep audio outside `wwwroot` and serve it through the media endpoint, which applies the visibility rule.
- A **Pending** artist is always saved as `Draft`.
- Save a newly titled Release or attach to a validated existing release owned by the artist with the selected release type; save Release, Track and TrackGenres in **one transaction**.
- Success banner (role status): Public: "“Title” is live. It now shows in Browse and Search." Otherwise: "“Title” was saved but is not listed publicly." Buttons "View new releases" and "Upload another".
- Show an upload progress indicator and disable the submit button while sending.

#### `feature/artist-settings`
**Goal:** the artist settings page. **FSD:** SCR-14 (FS-ASET-01 to FS-ASET-06), Appendix A.2. **Guide:** PG-15.

**Status:** Implemented on `develop`; the artist Settings view resolves its shared Security partial explicitly. Follow-request enforcement is implemented on `feature/follows`.

- Same two-pane page as the listener Settings, title "Artist settings", button "Back to studio", sections: Artist profile, Uploads, Audience & privacy, Notifications, Security, Display, Advanced, About. Artist settings live at `/studio/settings`; listener Settings always stays at `/settings`, including for accounts that also have the Artist role. Artist controls use the existing `SettingsCatalog`/`UserSettingsService` with an artist-specific page; listener Settings behavior remains unchanged.
- Real actions: Bio (max 500), Profile photo (png, jpg, webp; max 2 MB; square; at least 400 px; GUID file name; replace or delete the old file), Social links (http/https only, max 5), College.
- Upload defaults pre-fill the upload form. Audience: persist allow follows (`allowfollows`; `feature/follows` hides the Follow button and refuses requests when off), allow dedications on my songs (`allowded`, enforced on the wall, composer, details and create request), show play counts (`pubplays`), mark new uploads explicit.
- "Deactivate artist account" sets `Deactivated` for approved artists (profile and tracks disappear; login shows "Reactivate your artist account"). "Delete account" uses the existing password confirmation and removes tracks, files and the profile. "Export my data" returns JSON of tracks and statistics.
- Persistence migration: `AddArtistSettings` adds the artist photo path and expands the shared bio column; it is generated but **not applied**.
- Automated QA: `tests/IskolarTunes.Tests` covers the artist preference defaults and social-link URL rules.

### C. Listener side

#### `feature/persistent-player`
**Goal:** the music never stops while the user browses. **FSD:** section 3.3 (FS-PLY-01 to FS-PLY-11), US-001 to US-005. **Guide:** sections 4.1 to 4.4.
- **Partial navigation:** the layout holds the header, `<audio id="audio">`, the player bar and the side panel. A link or form marked `data-nav` is fetched with the header `X-Partial: 1` and only `#content` is replaced; history is updated with `pushState`/`popstate`; `initPage()` re-binds hearts, rows, chips and dialogs after each swap. Server side: when `X-Partial` is present, render without the layout. If the response is a redirect to the login page, do a full navigation (this now also benefits from `session.js`'s `itCheckSessionExpired`, so partial-navigation fetches should use `redirect: 'manual'` too). Anti-forgery tokens and the CSP must keep working.
- **Player module** (extend what `site.js` already has, do not duplicate — note `window.itPlayTrack(id, title, artist)` already exists from `feature/dedications` to play a track outside the current queue; reuse it rather than re-closing over `tracks`). State `{ queue, index, playing, shuffle, repeat }`, saved to `localStorage` (queue, index, shuffle, repeat only; favourites, playlists and settings always live in the database). `playTrack(id, contextIds)`, `togglePlay`, `next` (wraps; with shuffle picks a random other song), `previous` (restarts if more than 3 seconds in), progress bar with click and drag to seek, volume, repeat (off, all, one). UI blocks re-render from one `player:changed` event; the current row gets `.is-current`.
- **Player bar (FS-PLY-01):** responsive floating pill (up to 960 px wide and 96 px tall on desktop; 100 px tall on mobile). Keep volume separate from the seek/timestamp row; elapsed and total time track playback and scrubbing. Repeat off is gray; repeat all and repeat one are yellow, with distinct labels/icons. Desktop controls include mini vinyl, title and artist, Shuffle, Previous, Play/Pause, Next, volume, progress, timestamps, Repeat, Favorite, "Up next", and "Now playing details". On mobile, keep Play/Pause, volume, progress, timestamps, Repeat, Favorite, and Queue accessible. **Side panel (FS-PLY-07 to 09):** 340 px, tabs "Now playing" and "Queue", close button "Close panel". The Queue tab can add playable tracks shown on the current page; additions join the persistent queue and journey stops.
- **Streaming:** keep the existing `media/audio/{id}` endpoint. It must support HTTP range requests (`enableRangeProcessing: true`) and return 404 for a non-public track unless the viewer is its artist or an admin.
- **Counting plays:** after 30 seconds of a song, POST the existing `RecordPlay`. Respect "Private session" (`priv`): no history and no play record when it is on. Check `fix/play-count-integrity` first.
- **Favourites:** one heart shared everywhere (extend `likes.js`). Toggling must not start playback (`stopPropagation`). Emit a `favorite:changed` event; the header tab shows "Library (n)" when n > 0.
- **Settings read here:** `autoplay`, `rep`, `xfade`, `gapless`, `norm`, `eq`, `mono`, `showpnl`, `keyson` (shortcuts: Space play/pause, Ctrl+Right next, Ctrl+Left previous, Shift+Right/Left seek 5 s, Ctrl+S shuffle, Ctrl+R repeat, Ctrl+Up/Down volume; ignored while typing), `announce` (live-region text for screen readers — note `window.itAnnounceStatus` is already used by `dedications.js` and `session.js`, so this likely already exists; confirm and reuse), `spin` and `rmot` (vinyl animation, already wired in `prefs.js`).
- **Done when:** music keeps playing across five page navigations; seeking works; all hearts agree; the last row of a list is never hidden behind the bar (at least 130 px bottom padding).

#### `feature/library`
**Goal:** the "Your Library" page. **FSD:** SCR-03 (FS-LIB-01 to FS-LIB-09), US-026 to US-034. **Guide:** PG-04.
- **Data:** `Folder` (Id, OwnerId, Name, CreatedAt) and `Playlist.FolderId?`. **Approved scope expansion:** folders can contain public tracks, the listener's playlists, and public releases; folder items are stored separately and folder deletion clears playlist folder references first. Saved releases and saved artists are represented in the Library; integration with followed artists remains part of `feature/follows`. Optional download flag per item (`LibraryFlag`), see open decisions.
- **Route:** `GET /library?filter=&sort=&view=&q=`; `POST /library/createplaylist`, `/createfolder`.
- **`LibraryService.GetItems`** merges into one list: "Liked songs" (always present), the user's playlists, folders, saved releases, and saved artists. Each item: kind, name, creator, count, added date, meta text "Kind · creator". Release and artist items can be saved or removed from their detail pages; followed artists are integrated by `feature/follows`.
- **Filter chips** (one at a time): "All" (default), "Playlists" (also folders), "Albums", "Singles", "Extended plays", "Mixtapes", "Artists". **Search** "Search in your library" matches name and creator. **Sort menu** "Sort by": Recents, Recently added, Release date, Alphabetical, Creator (default from the `sort` setting). **Layouts** "View as": Default list, Compact list, Compact grid, Default grid (default from `libv`; `favfirst` pins Liked songs).
- **"+ Create"** menu: "Playlist" ("Create a playlist with your songs") and "Folder" ("Organize your playlists"). Dialog titles "New playlist" / "New folder", field "Playlist name" / "Folder name" with placeholder "My playlist", max 40 characters, trimmed. "Create" does nothing while the name is empty. Buttons "Cancel" and "Create".
- Count text "n items". Empty state: "Nothing here yet" and "Try a different filter or search, or create a playlist or folder." Library card actions use compact buttons stacked vertically at the right instead of underlined text links.
- Reuse the existing `PlaylistsController` for playlist management. Do not create a second playlist model.

#### `feature/search-results`
**Goal:** the results page for the header search. **FSD:** SCR-04 (FS-SRCH-01 to FS-SRCH-06), US-035 to US-039. **Guide:** PG-05.
- Route `GET /search?q=&type=all|songs|albums|artists|playlists|genres`. Change the header search form to point here. Keep `/tracks?search=` working (redirect). Typing updates results (debounce 250 ms); clearing the box returns to Discover.
- Search history: when the header search receives focus, show the three most recent distinct queries and a fourth "See all history" link to `/search/history`. Store history in this browser only. Selecting a history item searches for that query; every item on the history page is a clickable link to its results.
- Matching is case-insensitive. Use `EF.Functions.Like` and **escape `%` and `_`**. Songs: title, artist, college, genre, release type (public only, by plays, max 50). Artists: stage name, college (approved only). Releases and playlists: name and creator (public playlists only). Genres: name.
- Header "Results for “query”" with "n results". Chips: "All", "Songs", "Albums & releases", "Artists", "Playlists", "Genres". Add a sort filter with "Most played", "Newest" and "A–Z" options that sorts each result section. On All, a **"TOP MATCH"** card: first song (button "Play"), else artist ("Open"), else release.
- Sections hide when empty or filtered out. Song rows reuse the shared `_TrackRow` partial. No results: "No results for “query”", "Check your spelling, or try a title, artist, college, genre, or release type." and a "Browse catalogues" pill.

#### `feature/collections`
**Goal:** one page for every list of songs. **FSD:** SCR-05 (FS-COL-01 to FS-COL-04), US-040 to US-044. **Guide:** PG-06.
- Route `GET /collections/{kind}/{id?}?college=&genre=&type=` with one action and a switch on `kind`: `liked`, `playlist`, `release`, `filter`, `newest`, `top`, `type`, `recent`. Queries live in a service. `// TODO(decision)`: `playlist` may link to the existing `Playlists/Details` instead of duplicating it.
- Header: 190 px rounded gradient cover (colour = id mod 5), letter-spaced label (PLAYLIST, ALBUM, SINGLE, EP, MIXTAPE, COLLECTION, CATALOGUE, RELEASE TYPE, HISTORY), 44 px title, summary "n songs · m min" (omit minutes if 0). Gold "Play" pill, round "Shuffle" toggle (shares state with the player bar), song table (#, Title, Album, Plays, Time, heart).
- Titles: filter "CCIS · OPM" or "All songs"; newest "New releases"; top "Charts"; type "Single releases", "EP releases", and so on; recent "Recents".
- Empty message per kind (FSD OI-12). Liked songs: "Nothing here yet. Tap the heart on songs you love and they will show up here." Other kinds get their own short message.
- Only public tracks, newest or most played first as the kind says. "Recents" uses the user's `TrackPlay` history, distinct tracks, latest first.

#### `feature/journey-player`
Implemented on the feature branch. Weekly spotlight, persistent queue navigation, accessible stops and track metadata are covered by the player and spotlight regression tests.

**Goal:** the biyahe player and spotlight on Discover. **FSD:** SCR-02 (FS-HOME-01 to FS-HOME-05), US-019 to US-021. **Guide:** PG-03.
- **Spotlight:** label "ISKOLARTUNES SPOTLIGHT", 44 px title, "artist · college", gold "Play" and outlined "View playlist" (opens the Library), 220 px vinyl that spins only while playing. The spotlight track is the public track with the most plays in the last 7 days (else the newest).
- **LED display:** amber monospace, capitals. Line 1 "NOW PLAYING ► title" or "PAUSED ► title" (ellipsis if long). Line 2 "artist · college · duration" using the **real college**, not a fixed value.
- **Route:** a window of five songs: `start = clamp(i - 2, 0, max(0, length - 5))`. Each stop is a button with a circle, the song name and "Stop n" (n = position in the catalogue). Stops up to the current one are filled, the current stop shows a jeepney icon and an accent-coloured name, the route line fills `(i - start) / (stops - 1)`. Clicking a stop plays that song.
- Five labelled round controls: Shuffle, Previous, Play/Pause (larger), Next, Favorite. They call the player module and the favourite module; they never keep their own state.
- Must still work after navigating away and back.

#### `feature/follows`
Implemented on the feature branch. Followed artists appear in the Library and on the signed-in listener’s profile. The AddFollows SQL script is available for owner review.

**Goal:** follow artists. **FSD:** SCR-06 (FS-ART-01 to FS-ART-05), US-045 to US-049. **Guide:** PG-07.
- **Data:** `Follow` (UserId, ArtistProfileId), composite key, `CreatedAt`.
- `POST /artists/follow` toggles. An artist cannot follow themself. Button text "Follow" / "Following", `aria-pressed`. Refuse the request when the artist turned off "allow follows".
- Artist page: label "ARTIST", name, "college · Monthly listeners n" (n = distinct listeners in the last 30 days from `TrackPlay`), gold "Play", Follow toggle, cards "Popular" (top 10 by plays), "Albums" (release tiles that open the collection) and "Upcoming gigs" (see open decisions; empty text "No upcoming gigs.").
- Followed artists appear in the Library (filter "Artists", circular covers) and on the profile. Followers count feeds the Studio tile.
- Notify the artist "started following you." once notifications exist.

#### `feature/catalogues`
Implemented on the feature branch at `/catalogues`. Genre totals include legacy and multi-genre tracks, counting each eligible song once per tile.

**Goal:** "Browse catalogues". **FSD:** SCR-07, US-050 and US-051. **Guide:** PG-08.
- Header "Browse catalogues" with the line "Every way to explore IskolarTunes, in one place."
- Five cards of tiles (4-column grid, 6 px coloured left bar, bold name, secondary count): **Highlights** (New releases, Charts, Dedications, Your library), **Genres** (all 44 with counts, zero allowed), **Release types** (all 14), **Colleges** (CCIS, CAL, CE, COC), **Artists** (name and college).
- Counts are grouped queries on **public** songs only. Each tile links to the matching collection, artist or page.

#### `feature/dedications` — DONE (2026-11-30)
**Goal:** the "Para kay..." wall, reader and composer. **FSD:** SCR-08 (FS-DED-01 to FS-DED-06), US-052 to US-057. **Guide:** PG-09.

**Data**
- `Dedication` (Id, FromUserId?, FromName max 40, IsAnonymous, ToName max 40, TrackId?, Message max 140, IsHidden, CreatedAt). `FromUserId` uses `OnDelete(SetNull)`; the track FK uses `NoAction`, so `HideForTrackAsync` explicitly sets `IsHidden = true` and clears `TrackId` in the same transaction before track deletion.
- `DedicationReport` (Id, DedicationId, ReporterUserId, Reason, CreatedAt).
- Migration `AddDedications` is applied.

**Routes** (`DedicationsController`, `[Authorize]`) — implemented as built:
- `GET /dedications/wall` — partial, up to 6 newest non-hidden notes.
- `GET /dedications/compose` — partial with the track list and `anon` default.
- `GET /dedications/details/{id}` — partial reader dialog, 404 if hidden/missing.
- `POST /dedications/create` — JSON `{ ok, message, data: { id } }`.
- `POST /dedications/report` — JSON `{ ok }`.

**Wall (Discover, below the song shelf)** — matches FSD wording: "Dedications · Para kay...", "Dedicate a song", "Para kay {to}", rotation `((Id * 37) % 31 - 15) / 10` degrees, "Read dedication for {to}" accessible name.

**Composer** fields in FSD order (Para kay, Song, Your message with live counter, From, Send anonymously), **reader** dialog with Play song and Report.

**Server rules, as implemented in `DedicationService.CreateAsync`:**
1. Trim; empty either → "Add who it's for and a message first."
2. Over length (40/140/40) → "Too long."
3. Track must be Public and belong to an Approved artist; otherwise return "Choose a song to dedicate."
4. 5-per-hour rate limit → "Please wait before posting again."
5. Creation and editing check both the recipient label and the message for links and blocked words after Unicode normalization. A rejected edit preserves the original note.
6. Sender name resolution (Anonymous / typed / "A fellow iskolar").
7. Save; `// TODO(notifications)` left where the recipient notification goes once `feature/notifications` exists.
- `allowded` gating is implemented in `feature/artist-settings`: disabled artists' tracks are omitted from composer options and existing wall/details are hidden; create requests are rejected.

**Done when** — confirmed: anonymous/named/blank senders correct, empty-field validation correct, rate limit enforced, deleting a track hides its dedications without error.

#### `feature/notifications`
Implemented on the feature branch. The inbox, preferences and event hooks use the AddNotifications migration after AddFollows. Artist gig reminders can be created when the team adds a gig source.

**Goal:** the bell and the notification panel. **FSD:** FS-GLB-07, FS-GLB-11, FS-GLB-13, US-009 to US-011. **Guide:** sections 4.7 and PG-02.
- **Data:** `Notification` (Id, UserId, Type Release/Dedication/Follow/Gig/System, ActorName, Text, TargetType Track/Artist/Dedication/None, TargetId, IsRead, IsDeleted, CreatedAt). Index on (UserId, IsRead, CreatedAt desc).
- **`NotificationService.Create`** respects the user's settings: `nrel` for releases, `nded` for dedications, `ngig` for gigs; follows are always created.
- **Hooks:** a track becomes Public for the first time (notify followers), a dedication to a user (wire into the `// TODO(notifications)` left in `DedicationService.CreateAsync`), a new follower, an artist approved or rejected (System message "Your artist request was approved. You can now upload songs."), a new artist registered (notify admins).
- **Bell:** red unread badge (hidden at zero), accessible name "Notifications" or "Notifications, n unread". Panel title "Notifications", link "Mark all as read", tabs "All" and "Unread", groups "New" and "Earlier", time labels (5m, 2h, 1d), a read/unread dot, a remove button ("Remove notification"), and for follow items the buttons "Follow back" and "Dismiss". Clicking an item marks it read and opens its target (release: artist page and queue the song; dedication: reader dialog — reuse `dedications.js`'s `loadInto`; follow and gig: artist page; system: stays). Empty state: "You're all caught up" and "Watch this space for new songs, dedications, and gigs." Footer link "Notification settings".
- Routes: `GET /notifications?tab=`, `POST /notifications/read`, `/readall`, `/remove`. Header unread and favourite counts come from a view component. All AJAX fetches here must use `redirect: 'manual'` + `window.itCheckSessionExpired` per section 5.

#### `feature/listener-profile`
**Goal:** the profile page. **FSD:** SCR-09, US-058 and US-059. **Guide:** PG-10.
- Route `GET /profile`. A 150 px circle with the user's initial, label "PROFILE", display name (44 px), stats "n playlists · n following" (leave the follower number out until it exists).
- Card "Public playlists" with cover tiles that open the collection ("Liked songs" appears only when `favpub` is on). Card "Following" with a chip per followed artist; empty text "Not following anyone yet."
- Respect `vis` (profile visibility). Editing name, photo and college stays in Settings > Account.

### D. Finish the two "Coming soon" settings

#### `feature/explicit-content`
- Make `expl` a `Live` setting in `SettingsCatalog`. The upload form includes the explicit flag ("Contains explicit lyrics"); retain that field when integrating this behavior.
- When `expl` is off, hide explicit tracks everywhere (Home, Trending, Search, Collections, Catalogues, Browse). Use the same helper as `PublicTracks()` so no listing forgets it.

#### `feature/listening-activity`
- Make `actv` a `Live` setting. Show a "Recently played" list for the owner and, when `actv` is on and `priv` is off, on their profile (no friends system exists, so "visible to people who can see the profile").
- Uses the existing `TrackPlay` data. Check that `RecordPlay` respects "Private session" (`priv`). The "Recents" collection from `feature/collections` can share the query.

### E. Final

#### `feature/ui-polish-1` — DONE (2026-11-30, scoped)
A reduced first pass, done before most Must-priority branches existed, covering only what was buildable at the time:
- **Session-expiry fix:** `wwwroot/js/session.js` (`window.itCheckSessionExpired`), wired into `likes.js`, `settings.js`, `dedications.js` via `redirect: 'manual'`. **Every new AJAX call in every future branch must follow this same pattern** (see section 5).
- **Skip link:** "Skip to main content" added to `_Layout.cshtml`, `_AuthLayout.cshtml`, `_SettingsLayout.cshtml`, each `<main>` given `id="mainContent"`.
- **Restyled Delete confirmation pages:** `Tracks/Delete.cshtml` and `Playlists/Delete.cshtml` now use the app's own `it-` classes instead of raw Bootstrap.
- Already true before this branch (confirmed, not duplicated): table-responsive wrapping on Tracks, `window.confirm` on Settings Reset and Delete-account, focus-visible outlines, `prefers-reduced-motion` + the `rmot`/`spin` settings already stopping the vinyl, header collapsing to a hamburger menu on narrow screens.

#### `feature/ui-polish` (full pass — still to do)
Everything the generic polish spec asks for, once the pages it covers exist:
- Responsive layouts (FSD section 8): 768 to 1023 px search collapses to an icon and grids lose columns; below 768 px a bottom tab bar, full-width player, scrollable tables. Reference layout 1280 x 800. Applies especially to Library, Search, Collections, Journey player and Studio; the Admin pages now exist and also need the responsive/accessibility review.
- Accessibility pass to WCAG 2.1 AA: contrast 4.5:1 in both themes and high-contrast mode, keyboard use, focus outlines, ARIA states, touch targets at least 40 px.
- Branded 403, 404 and 500 pages — **already satisfied** by the existing `Home/Status` action and `Error.cshtml`; just extend them to any new routes.
- Friendly empty states for every list in the newly-built pages.
- Toast with retry on network failure (beyond the session-expiry case already fixed).
- Replace any remaining "PUPlay" text with "IskolarTunes" (none found as of 2026-11-30 — recheck after new branches land, since copy-pasted scaffolding sometimes reintroduces it).
- Add confirmation dialogs for anything new with a destructive action (Studio's "Delete track", "Deactivate artist account", etc.), following the Tracks/Playlists Delete-page pattern from `ui-polish-1`.

#### `feature/tests`
- xUnit project `IskolarTunes.Tests`. Cover: `UploadService.Validate` (each error and the order, the 5-genre limit), search (title, artist, college, genre, release type, escaping `%` and `_`, ignoring non-public), Fair Rotation (equal turns per artist, stops at 20), settings (rejects unknown keys, bad options, out-of-range sliders, reset restores defaults), `DedicationService` (sender name rules, rate limit, empty fields, artist setting off — the last one once `allowded` gating is implemented), the journey window (`start = clamp(i - 2, 0, len - 5)` for 1, 3, 5, 20 songs), authorization (a listener cannot open `/studio`; an artist cannot edit another artist's track, expect 404).

#### `release/final`
- Merge `develop` into `master`. Make sure no secrets are in the repository, migrations apply on a clean database, the seed is idempotent, the README explains setup (connection string, user-secrets, admin password), `AllowedHosts` is set for the real host, and `fix/deployment-configuration` is merged.
- Run the manual walkthrough in section 10.

---

## 9. Open decisions (answer these before the branch that needs them)

| # | Question | Suggestion | Needed by |
|---|---|---|---|
| 1 | Maximum audio upload size (FSD OI-02) | 30 MB in config `Uploads:MaxBytes`; also set Kestrel and form limits | upload-form-v2 |
| 2 | [Resolved] `ArtistProfile` table or fields on `ApplicationUser` | Use `ArtistProfile` for stage name and status; reuse `Bio` and `UserSocialLink` | artist-accounts (implemented) |
| 3 | Review the blocked words for dedications | Maintain whole words and phrases in DedicationService. Test both ordinary names and rejected posts in DedicationIntegrityTests. | dedications |
| 4 | Social sign-in for artists (FSD OI-08) | Not offered in version 1 | external-login |
| 5 | "Downloaded" filter and offline mode (FSD OI-10) | Remove the filter; offline downloads and save-for-later are out of scope for v1 | resolved in `feature/library` |
| 6 | Gigs: no screen creates them (FSD FS-ART-05, `ngig`) | Seed sample gigs, or a small Studio form (Could) | follows |
| 7 | Profile visibility option "Followers" (FSD has 3 options, catalog has 2) | Keep "Everyone" and "Only me" | listener-profile |
| 8 | Playlist name limit: FSD dialog says 40, the column allows 100 | Limit the dialog to 40, keep the column | library |
| 9 | Language: Filipino strings exist only for the Settings page | English everywhere else for now | ui-polish |

---

## 10. Testing and definition of done

**Every branch is done when**
- `dotnet build` passes and the migration (if any) applies on a database that already has data.
- Every acceptance line of its FSD user stories passes, and all UI text matches the FSD wording (with "IskolarTunes").
- Every POST has the anti-forgery token, every record id is ownership-checked, user text is encoded, icon-only buttons have accessible names, and both themes look right.
- Every new authenticated AJAX call uses `redirect: 'manual'` + `window.itCheckSessionExpired` (section 5).
- No secrets, no new warnings, no copied code or branding from other streaming apps.
- The checkbox in section 7 is ticked in the same pull request.

**Manual walkthrough before `release/final`**
1. Register a listener, sign out, sign in with "Stay signed in", reset the password by email.
2. Register a new artist, see Pending, approve in Admin, upload a Public track and a Draft track.
3. Play a song and navigate across five pages: the music never stops.
4. Heart a song from the journey card, the player bar and a list row: all hearts agree and "Library (n)" updates.
5. Filter Discover by CCIS and OPM, clear the filters, open "Open page".
6. Search "ccis", "opm", an artist name and nonsense text: each section and the empty state work.
7. Create a playlist and a folder; filter, sort and change layout in the Library.
8. Follow an artist: the artist gets a notification; use "Follow back".
9. Post a dedication with and without anonymity; open it from the wall and from a notification; try six posts in an hour.
10. Change theme, density, text size and high contrast; reload and confirm they persist; use "Reset all settings".
11. Hide and republish a track; delete a track and confirm its file, likes and playlist rows are gone and its dedications are hidden.

**Project is done when** (FSD Appendix C): every Must and agreed Should story passes; both themes pass 4.5:1 contrast and everything works by keyboard; no secrets in the repository; uploads are validated, stored outside `wwwroot` and served with range support; music keeps playing while navigating; an admin can approve artists and take down reported tracks.

---

## 11. Change log

| Date | Change | By |
|---|---|---|
| 2026-11-29 | First version: snapshot of `develop`, 23 branches, conventions, open decisions | Claude |
| 2026-11-30 | `feature/dedications` and `feature/ui-polish-1` implemented and marked done; conventions updated with the AJAX session-expiry pattern; open decision #3 flagged for revisit | Claude |
| 2026-11-30 | Reconciled with `develop` at `ee15634`: marked merged foundations, documented the TrackGenre integration gap and local pending migration, corrected CSP/dedication status, and added the remaining dependency-aware order | Copilot |
| 2026-12-01 | Added the user-defined `feature/admin-page` scope for account controls, content management, reversible archives, and ownership/history transfer | Copilot |


### User-directed campus feature expansion

See [Campus Soundscape branch specification](CAMPUS-SOUNDSCAPE.md) for the first branch. Complete and review each branch in user-priority order before starting the next.
