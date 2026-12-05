# IskolarTunes project handoff and to-do

Admin handoff dated 2026-12-02 (Asia/Manila)
Repository: `ycerdari/IskolarTunes`  
Primary integration branch: `develop`  
Admin handoff branch: `feature/admin-page`

This file is a practical handoff/checklist. `docs/ROADMAP.md` remains the source of truth for feature scope, exact FSD wording, project conventions, and dependency order. Read it before changing code; do not add work that is not in an approved roadmap spec or explicitly approved by the project owner.

## Four feature branches prepared for review on December 4, 2026

The branches build on `develop` at `bc296e0`. Review them in order. Each branch contains the changes from the previous branch.

1. `feature/journey-player` adds the five-stop journey and keyboard-operated player panel.
2. `feature/follows` adds the follow relationship, artist counts, Library integration and the Following section of the listener’s own profile.
3. `feature/catalogues` adds the public catalogue and links to collections.
4. `feature/notifications` adds the bell, inbox and event notifications.

For the two new migrations, see the SQL Server instructions in `README.md`. The team still needs to run the scripts against a disposable SQL Server database with existing data and check the four features in Samsung Internet.

## Admin working state recorded on December 2

- `develop` and `origin/develop` point to `9f542d6` (`Complete artist upload and listener UI fixes`). The branch was pushed before this feature branch was created.
- `feature/admin-page` was created from that commit. It currently has uncommitted changes; preserve them. Do not reset, clean, switch away from, commit, or push this work without coordinating with the owner.
- The roadmap has a user-approved `feature/admin-page` specification; its status now reflects the current uncommitted implementation.
- Account list/search, role controls, suspension/archive/restore, content category listing/search, inline metadata editing, reversible content archive/restore, and account-content/history transfer are implemented on this branch. The transfer records an audit row, retains report attribution, merges duplicate likes/saves, and keeps audio paths and original timestamps unchanged.
- The focused .NET suite passed 16/16 tests, the existing player JavaScript suite passed 9/9, and the application build succeeded. This does not replace manual account-flow review, Samsung Internet walkthroughs, or SQL Server migration testing.
- Migration `20261201183208_AddAdminPageManagement` and `Data/Migrations/Scripts/AddAdminPageManagement.sql` are generated but have not been applied. Do not change a database as part of this handoff. The project owner uses SQL Server Management Studio 22 (SSMS 22).
- The configured local database migration history has changed over time. Check `__EFMigrationsHistory` in the exact target database before applying any script. Do not rely on an old roadmap snapshot or apply migrations automatically.
- Never inspect, print, request, or commit OAuth, connection-string, email, or admin-password secrets. Local credentials belong in .NET User Secrets.

## Immediate work: `feature/admin-page`

The approved scope is broader than the existing FSD OI-14 moderation console. Keep OI-14 behavior and exact FSD wording intact; implement the additional account/content-management requirements only as documented in the new roadmap spec and below.

### Confirmed product decisions

- Manage Listener and Artist accounts: search, suspend/reactivate, reversible archive/restore, and Listener/Artist role changes.
- Never grant, remove, or change the `Admin` role from the new management UI. Protect the current signed-in admin from self-lockout and prevent suspending/archiving the last active admin.
- Suspension/archive prevents sign-in and hides the affected user's public content. Restoring/reactivating should restore eligible content without changing its prior visibility/moderation state.
- Archive Identity accounts instead of physically deleting them.
- Manage tracks, releases, playlists, folders, and dedications. Admins may edit validated user-facing metadata and moderation state, but not audio files, credentials, rights-confirmation records, primary keys, or original creation timestamps.
- Content removal is soft-delete with admin restore.
- Transfer archived-account content and activity/history to another active owner. Artist-owned tracks/releases require an existing Artist profile or a new Pending profile. Preserve timestamps and history; do not transfer credentials, security data, or personal settings.
- Retain the existing artist approval and track/dedication report workflows.
- Any new migration must be reviewable as a SQL script for SSMS 22, and must not be applied until the owner explicitly approves.

### Checklist

#### 1. Stabilize and verify the current account work

- [ ] Inspect the full diff and preserve all current branch changes. Confirm `git status --short --branch` before/after each work session.
- [ ] Review account management service behavior for transaction rollback, validation errors, role assignment/removal, stage-name uniqueness, admin-role protection, last-admin protection, and concurrent admin changes.
- [x] Ensure account-control forms post explicit false values for unchecked booleans; never rely on disabled checkboxes being submitted.
- [ ] Verify archived/suspended accounts cannot sign in through every supported entry point: listener login, artist login, external login, two-factor/recovery flow, and an already-issued cookie/session. Security stamps are updated when account state changes; verify the effective session-revocation interval.
- [ ] Verify restoring an account does not accidentally clear a legitimate Identity lockout or alter passwords, external logins, MFA, or security configuration. Keep admin suspension/archive state distinct from normal Identity lockout.
- [ ] Verify adding the Artist role creates or restores an Artist profile as Pending when approval is required; it must not grant publishing access implicitly.
- [ ] Check the artist profile page, artist Studio, public listings, search, library, playlists, collections, media/audio access, reports, and dedications for suspended/archived owner filtering. Admin pages must still be able to inspect hidden records using explicit admin-only query-filter bypasses.
- [ ] Add targeted automated tests for account search, role limits, self-protection, last-admin protection, suspend/archive/restore, session invalidation, and artist approval behavior.

#### 2. Define safe account-archive and transfer rules before implementing transfer

- [ ] Create a transfer matrix for owned content and activity/history. Inspect every foreign key and dependent model before changing IDs.
- [x] Explicitly decide treatment of `Tracks.UploaderId`, `Releases.OwnerId`, `Playlists.OwnerId`, `Folders.OwnerId`, `FolderItems`, `TrackLikes`, `TrackPlays`, `LibrarySavedReleases`, `LibrarySavedArtists`, `Dedications`, and both report types.
- [x] Preserve report attribution and record source, destination, and transferred record identifiers in the transfer audit. Dedication display names and original timestamps remain unchanged.
- [x] Merge duplicate likes and saved release/artist records using the earlier timestamp; playlist/folder items stay attached to their transferred container records.
- [x] Transfer private playlists and folders with their existing contents; retain reports against the original reporter. The source account is archived rather than physically deleted.
- [x] Validate an active destination and require an existing Artist profile or a newly created Pending profile for transferred artist content.
- [ ] Transfer runs in a serializable transaction and leaves track file paths unchanged; add rollback/failure-path coverage and validate against relational SQL Server behavior.

#### 3. Finish admin content management

- [ ] Add admin-only content list/search/detail views and routes for tracks, releases, playlists, folders, and dedications, with useful type/status filters and bounded result pages. Category listing/search and inline edit controls are present; confirm whether dedicated detail routes are required by the accepted spec.
- [x] Add server-side validated metadata editing for the approved editable fields. Audio upload, rights confirmation, IDs, and original creation timestamps are outside the admin edit form.
- [x] Implement reversible soft-delete and restore for each supported content type. Soft-delete remains distinct from track visibility (`Public`/`Unlisted`/`Draft`) and dedication moderation hiding (`IsHidden`).
- [ ] Ensure list, search, playback/media, library, artist, and report queries consistently exclude soft-deleted items for normal users. Ensure admins can still find/restore them.
- [ ] Handle relationships safely when restoring/deleting folders, playlists, releases, or tracks. Preserve report rows and dedication behavior; avoid cascade deletion or SQL Server multiple-cascade-path regressions.
- [ ] Add anti-forgery validation to every write, role authorization on every admin route, server-side validation, clear success/error feedback, and confirmation for destructive-looking actions.
- [ ] Add tests for metadata validation, soft-delete filtering, restore, relationship handling, report preservation, and transfer conflict/rollback behavior.

#### 4. Database and migration workflow

- [ ] Finish model and query design first; inspect the current migration chain and `Data/Migrations/ApplicationDbContextModelSnapshot.cs`.
- [x] Generate one feature migration after models are stable. Do not edit already-applied migrations and do not apply the migration automatically at application startup.
- [ ] Build and test the migration against a disposable SQL Server database with representative existing rows and foreign keys.
- [x] Generate a SQL script that checks `dbo.__EFMigrationsHistory` before changing anything and applies only the new feature migration. The `AddAdminPageManagement.sql` script has an already-applied guard and does not apply earlier migrations.
- [ ] Give the script to the owner to inspect and run in SSMS 22. Do not connect to, alter, or update the owner’s database without explicit approval.
- [ ] After the owner runs the script, verify the migration row and schema in SSMS 22 before recommending application startup against that database.

#### 5. Accessibility, UI, and regression QA

- [ ] Use existing IskolarTunes styles, Razor conventions, responsive layout, and accessible names; do not introduce a UI framework or copy another music service’s branding.
- [ ] Verify keyboard use, focus-visible states, labels, table responsiveness, confirmations, empty states, and both light/dark themes. Test on Samsung Internet as the project owner’s browser.
- [x] Run automated QA for this implementation: full .NET suite (16/16), existing JavaScript tests (`node --test tests/player.test.js`, 9/9), and application build all pass. Continue this requirement for later code changes.
- [ ] If the app executable is locked by a running Visual Studio app, do not stop the owner’s process. Build to a temporary output directory, e.g. `dotnet build IskolarTunes.csproj --no-restore -p:UseAppHost=false -o "$env:TEMP\IskolarTunes-QA-build"`.
- [ ] The existing build emits a SixLabors.ImageSharp licensing warning. Report it as existing; do not add or expose license credentials.
- [ ] Before declaring the feature complete, run the roadmap's account/admin walkthrough plus regression checks for listener playback, track upload, library, collections, reports, and dedications.

## Remaining roadmap work after `feature/admin-page`

Use `docs/ROADMAP.md` section 7 and each section 8 branch spec as the authoritative checklist. Recommended dependency-aware order, honoring the owner's request to do the admin work now:

1. **`feature/admin-page` (active, user-directed):** finish the scope above; build, test, prepare migration SQL, and wait for owner database approval.
2. **`feature/follows` (Should):** follow/unfollow artists; enforce the artist `allowfollows` setting; add artist page follow counts and library/profile integration. Notifications are still pending.
3. **`feature/journey-player` (Should):** journey/jeepney queue and player-panel behavior on top of the persistent player; preserve accurate stop-to-track mapping and accessibility.
4. **`feature/catalogues` (Should):** catalogue browse cards for highlights, 44 genres, 14 release types, colleges, and artists, with counts based on eligible public content.
5. **`feature/notifications` (Should):** notification model/service/bell, settings, follow/dedication/release/system hooks; depends on follows and dedications.
6. **`feature/listener-profile` (Should):** `/profile`, playlists/following, and visibility rules; depends on follows.
7. **`feature/explicit-content` (Should):** make `expl` live and consistently filter explicit tracks across all listener-facing surfaces.
8. **`feature/listening-activity` (Could):** make `actv` live and show recent plays according to activity/private-session settings.
9. **`feature/ui-polish` (Should):** responsive and WCAG 2.1 AA review across the finished app, including the new admin pages; confirm Samsung Internet behavior.
10. **`feature/tests` (Should):** close remaining automated test gaps across existing features. There is already an xUnit test project; extend it rather than creating a duplicate project.
11. **`release/final` (Must):** only after accepted feature work; follow the roadmap release checklist and owner-led walkthrough. Do not merge to `master` unless the owner explicitly requests the final release.

Some specs already have implementations or follow-ups in `develop`; check the current branch and roadmap before reimplementing. In particular, `feature/admin-console` core moderation, `feature/dedications`, player, library, search, and collections are already present per the roadmap. Do not reopen completed work unless there is a specific verified bug.

## Collaboration guide: owner, AI assistants, and developers

### Project owner / student

- Decide feature scope and resolve open product decisions; do not let an AI invent behavior for account deletion, content ownership, moderation, or privacy.
- Keep work on `develop` for integration and one `feature/*` branch at a time. Never use `master` as a development branch.
- Review changes before committing/pushing. The current admin branch has uncommitted work; coordinate before anyone stages, commits, pushes, or switches branches.
- Run the SQL script in SSMS 22 only after reviewing it. Share migration errors without sending connection strings or credentials.
- Perform browser walkthroughs in Samsung Internet for visible flows and report the exact route, steps, and error text.

### Planning/review AI (for example, Claude or a chat assistant)

- Read `docs/ROADMAP.md`, this handoff, relevant implementation, and `git status` before proposing edits.
- Break work into one branch-sized task, list affected files and acceptance checks, identify schema/security risks, and ask the owner when a choice affects data retention, ownership, permissions, or UI behavior.
- Review diffs for correctness, authorization, ownership validation, anti-forgery, query-filter consistency, migration safety, accessibility, and exact FSD wording.
- Do not duplicate the implementer's edits or delegate/rewrite unrelated areas. Never request or reveal secrets.

### Implementation AI (for example, GitHub Copilot in Visual Studio)

- Read `docs/ROADMAP.md` section 5 and the relevant branch spec before coding. Work only on the active feature branch and agreed task.
- Inspect prior art and existing service/query patterns before adding new abstractions. Keep controllers thin, put business rules in services, and use typed view models.
- Implement the smallest complete change, add or update targeted tests in the existing xUnit/Node test suites, and run build plus automated QA.
- Report files changed, migration name/state, test/build output, known warnings, and any unresolved decisions. Never claim a test or migration passed unless it was run.

### Human developer / reviewer

- Start with `git status --short --branch`, `git log -5 --oneline`, and relevant branch/remotes. Do not overwrite another contributor's uncommitted work.
- Confirm the active branch and feature scope; check remote unmerged fix branches under section 6 of the roadmap before starting related work.
- Review the entire diff, not just the final patch. Inspect EF migrations and SQL FK delete behavior for cascade paths; run `git diff --check`, build, and the affected automated tests.
- Keep migrations reproducible and isolated. Do not apply database changes or merge/push without owner approval.
- Hand off with a short summary: branch/commit, changed files, validation results, migration status, known limitations, and the next step.

### Suggested AI task prompt template

> Read `docs/ROADMAP.md` and `TO-DO.md`. We are on `feature/admin-page`. Implement only: **[one checklist item]**. First inspect current Git state and relevant code; preserve unrelated/uncommitted changes. Follow roadmap section 5, use existing service and view-model patterns, add focused automated tests, and do not apply migrations or commit/push. Before editing, list the files you expect to change. Afterward run the build and relevant automated tests, report exact results, migration impact, remaining risks, and the next checklist item. Ask before making any data-retention, ownership-transfer, or security-policy decision not already specified.

## Working agreements and safety reminders

- Exact FSD text wins for existing requirements; user-defined admin expansion is not FSD wording. Mark that distinction in UI/specs.
- Every admin endpoint must enforce admin authorization server-side. Hiding a link or button is not access control.
- Every write validates input server-side and anti-forgery tokens are required. Encode user text; do not use `Html.Raw` for user-provided data.
- Treat every browser-provided id as untrusted. Confirm the record exists, the requested operation is allowed, and all related content/ownership constraints are valid.
- Keep public-content predicates consistent: visibility, approved artist profile, account state, and soft-delete state all matter. Review direct queries that do not use `PublicTracks()`.
- Preserve existing audio files and history during soft-delete/transfer unless a separately approved data policy says otherwise.
- No secrets in code, `appsettings.json`, logs, screenshots, commits, or this file. No unapproved DB updates, commits, pushes, or merges.
- When committing is explicitly requested, use a short imperative message and include the repository's required Copilot co-author trailer.
