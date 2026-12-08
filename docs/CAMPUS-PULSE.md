# Campus Pulse — feature/campus-pulse

## Baseline and installation

Apply after UI v2, Campus Soundscape and Unheard/Fair Rotation. This patch is based on the supplied archives, not a live remote repository. Preserve and commit the locally generated AddCampusSoundscape migration first; the supplied archives do not contain that migration. Check for upstream changes before copying replacements. The patch paths are relative to the directory containing IskolarTunes.csproj.

In Visual Studio, switch to a branch that includes the previous two features (or their merged integration branch), ensure Git Changes is clean, and create `feature/campus-pulse`. Copy the `IskolarTunes/` directory contents from the ZIP into the project root, or apply the Git patch after `git apply --check campus-pulse.patch`. Build the solution.

## Database migration (required)

In Visual Studio Package Manager Console, select the IskolarTunes project. Confirm the previous migration was generated and applied, then run:

```powershell
Add-Migration AddCampusPulse
```

Inspect the generated migration; it should add a CampusPulseVotes table (UserId primary key + FK to AspNetUsers with cascade delete; ManilaDay date and indexed; VibeCode max length 24). It should not drop tables or repeat Campus Soundscape schema changes. Back up the intended development database and verify the connection. For the LocalDB configuration previously used by this project:

```powershell
$env:ISKOLARTUNES_DESIGNTIME_CONNECTION = "Server=(localdb)\MSSQLLocalDB;Database=IskolarTunesDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
Update-Database
```

The variable is session-scoped. The design-time factory otherwise uses an intentionally invalid placeholder. Do not commit connection secrets or change the factory to hardcode your local database. For other developers, use their intended development connection. Include the new migration and model snapshot in the commit.

## Behavior

- Authenticated listeners can select Chill, Focus, Energy or Sentimental, update the selection or clear it. No free-text responses, health diagnosis, or location tracking.
- One stored row per account, protected by a primary key; current day is calculated in Manila (UTC+8). A new day excludes old rows. Withdrawal removes the account's row even when it is stale. Older rows are deleted opportunistically after a successful vote or withdrawal, not by a scheduled retention job; inactive deployments may retain stale rows until the next participation. Account deletion cascades.
- No individual selection is published to other users. The record is account-linked in the database, so it is not fully anonymous. Public-to-signed-in-listeners results require at least 10 participants and 5 selections per displayed vibe; percentages are rounded to the nearest 10 percentage points among displayed categories. They may not total 100%. Small categories never contribute to the mix. These are safeguards, not a formal differential-privacy guarantee; repeated observations of changing aggregates can still permit inference.
- The leading displayed vibe(s), including ties at the published rounded share, map to existing genre names. FairRotation chooses up to 12 non-explicit public tracks from approved active artists, one per artist, matching primary or linked genres. When there are no publishable votes or matching tracks, a clearly labelled general discovery mix is used. No new AI services, analytics trackers, scheduled tasks, or dependencies.
- Discover and Browse links open `/campus-pulse`. Play mix and per-track Play use the existing docked player queue context. Vote forms use regular POST/redirect/GET (which may interrupt playback), with antiforgery tokens. Existing player JS remains unchanged.

## Acceptance checks

1. Build; inspect migration, apply to intended development database. Run `dotnet test tests/IskolarTunes.Tests/IskolarTunes.Tests.csproj` and `node --test tests/*.test.js` from project root.
2. Sign in; visit Discover, Browse and `/campus-pulse`; verify signed-out access is challenged.
3. Cast a selection, refresh, change it; verify one database row for the account. Clear it, and confirm the row is removed. Submit invalid code/absent antiforgery token; verify rejection. Check separate accounts cannot alter each other's votes.
4. With fewer than 10 valid accounts, verify no aggregate. With 10+ accounts and at least 5 votes in a vibe, verify rounded shares, small-category suppression and genre match. Verify old days, suspended/archived accounts, drafts, unlisted/deleted tracks, explicit tracks and unapproved artists do not contribute.
5. Confirm fallback and empty catalogue messaging; play the mix, advance tracks, and navigate with the docked player. Verify mobile/desktop, keyboard focus and both themes.
6. Check concurrent first submissions do not create duplicate rows. Check Manila midnight excludes previous-day selections and next participation purges stale rows.

Suggested commit: `feat: implement Campus Pulse daily community music mix`

## Verification limits

Source patch and tests prepared; .NET SDK, SQL Server and browser runtime are not available in the packaging environment. Generate migrations locally and run the C# tests and manual acceptance checks before merging.
