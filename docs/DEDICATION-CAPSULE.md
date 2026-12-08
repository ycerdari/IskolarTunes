# Branch 05 — Musical Time Capsule

Independent feature based on the original v2 archive plus the UI v2 patch. Includes the shared sticky listener header and feature drawer (theme, hamburger, profile). No dependencies on Branches 01–04. The existing public dedication wall is unchanged.

## Behavior
- Authenticated users create private letters for themselves. Choose a public, approved artist's song that accepts dedications, a label (80 chars), letter (500 chars), and a future date within ten years. Maximum 50 stored capsules per user. Search before drafting; searches clear unsaved text.
- Server calculates Manila dates using UTC+08. At midnight on the chosen day the owner can open the letter. No scheduler, email, or public posting. No early opening or editing; deletion is available with confirmation.
- Every read and deletion is owner-scoped. The list projects only label, ID and date/status. Open queries enforce ownership and unlock date before selecting the letter/song. POSTs require antiforgery tokens. Responses request no-store. Labels are visible to the owner before opening. This is application-level privacy, not encryption against database operators or backups; avoid highly sensitive letters.
- Songs are rechecked when opened, including artist dedication settings. If a song disappears, the letter remains. TrackId is a logical reference rather than a foreign key so deleting a song cannot block deletion or remove the letter. Owner FK cascades on hard account deletion; archived accounts remain subject to existing account policies.
- Create and delete use standard full-page POST/redirect, which may interrupt current playback. Existing player handles playback after opening. No audio is copied or stored with the letter.

## Install on an independent branch
Start with a clean `develop` containing the UI v2 baseline. Create `feature/dedication-capsule`. Copy the archive's IskolarTunes folder contents into the matching project root or use the included patch from that root (`git apply --check dedication-capsule.patch`, then `git apply dedication-capsule.patch`). If drawer is already installed or another branch has changed the shared layout or DbContext, merge rather than replace those files. Do not apply both the archive and patch. Never copy the .git directory.

Build. In Visual Studio Package Manager Console:

```powershell
Add-Migration AddDedicationCapsule
```

Inspect the new migration: only the DedicationCapsules table, owner FK and index should be added on this baseline. If there are unrelated schema differences, resolve them before applying. Back up the development database. For the previously configured LocalDB:

```powershell
$env:ISKOLARTUNES_DESIGNTIME_CONNECTION = "Server=(localdb)\MSSQLLocalDB;Database=IskolarTunesDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
Update-Database
```

Run the app and open `/dedication-capsule` from the feature drawer. Commit the migration and snapshot along with source changes. If multiple independent migrations have divergent snapshots, regenerate/reconcile migrations on the integration branch; do not overwrite the accumulated snapshot blindly. Prefer a separate development database per independent branch if schemas diverge.

## Acceptance tests
1. Create a capsule with tomorrow's date; reject today/past/invalid dates. Search for a song, including beyond the initial 100 options.
2. Verify list and HTML contain neither the sealed message nor track metadata. Direct `/dedication-capsule/open/{id}` returns 404 before the date; another account gets 404 even after unlock and cannot delete it. Test with a forged POST and no antiforgery token.
3. Test unlock on a disposable development database with a seeded past date; no clock changes needed. Verify letter and playback, and unavailable-track fallback.
4. Verify confirmation and deletion of sealed/unsealed capsules; public dedications unaffected. Validate light/dark, mobile, sticky header, drawer and partial navigation.
5. Run `dotnet test tests/IskolarTunes.Tests/IskolarTunes.Tests.csproj` and `node --test tests/*.test.js`.

## Verification limits
The source was inspected and JavaScript regression tests run in the preparation environment. .NET 11 SDK and SQL Server are not available there: C# tests, Razor compilation, SQL migration and full app runtime need local testing.
