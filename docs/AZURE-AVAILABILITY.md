# Azure SQL recovery and playback continuity

Recovery v2 builds on the deployed backend QA branch. No migration, new package, billing change or permanent keep-alive is required.

## Behavior

- Azure starts without blocking on SQL seeding. The first normal request starts a shared recovery operation in a new scope. Approved HTML navigations and new audio range requests can wait up to 70 seconds for that shared operation. Other requests normally wait up to three seconds. A visitor disconnect cancels only their wait.
- Recovery is demand-driven. Failed operations impose a cooldown, with exponential backoff up to 60 seconds for recognized transient errors. There are no scheduled database pings. The operation has a 90-second cancellation deadline; provider operations that do not honor cancellation can take longer.
- Only connection opening retries within a recovery attempt. Up to five opens share the deadline with delays of 2, 4, 6 and 8 seconds. A failure after opening never replays the seeder or controller within that attempt.
- The first successful operation seeds the existing roles and genres (and follows the existing seeding policy); later observed outages probe with SELECT 1 rather than reseeding. Keep Seed__AdminPassword absent in production. The local default seeding behavior is unchanged.
- Known nested SQL transient exceptions escaping the downstream request pipeline invalidate readiness. The app returns 503 if the response has not started. It never retries a controller action or an existing transaction. An interrupted stream cannot be replaced with a 503 once headers are sent.
- The standalone recovery page is independent of Razor, Identity, CSS assets and SQL. Approved GET pages such as Login with a local ReturnUrl reload their current URL after ten seconds. A per-tab counter caps retries at six in five minutes. Blocked storage leaves manual navigation available. POSTs, OAuth callbacks and reset URLs never receive the retry script. Non-browser clients receive a JSON 503.
- Selected read requests honor Retry-After only on a same-origin HTTP 503 marked X-IskolarTunes-Recovery: retry-read. Up to eight retries start within 105 seconds. Pending reads share a status banner. A newer search cancels the older read. The player checks last-known readiness on media errors before deciding whether to skip. Buffering, browser autoplay limits and expired authentication can still interrupt playback.
- GET /health/live reports process liveness and a deployment marker. GET /health/ready reports last-known readiness only; it is not an active database probe. Neither endpoint triggers recovery, queries SQL, exposes credentials, nor invokes Identity. A database can pause before the next normal request detects it. Check the release and build fields after publishing.
- The application cannot make Azure F1 continuously resident, recover exhausted SQL quota, or prevent Azure platform outages. Do not enable continuous database keep-alives or overage billing as part of this change.

## Local checks before commit (Developer PowerShell)

From the availability worktree, inspect `git status`, `git diff --check` and the patch. Use a development connection string or a disposable SQL database, never production for destructive tests. Existing .NET 11 SDK and Node are required. Release builds also need the existing valid ImageSharp license via an environment variable or authorized local configuration; do not commit it.

```powershell
dotnet build IskolarTunes.slnx
dotnet test tests/IskolarTunes.Tests
node --test tests/*.test.js
```

The gate tests allow up to 30 seconds for test scheduling, without changing the default three-second production visitor wait. A separate zero-wait regression verifies that a timed-out visitor does not cancel or duplicate recovery.

For a local demand-driven integration check, set `Availability__UseOnDemandRecovery=true` in the process environment, choose a disposable database with migrations applied, and start the app. With SQL initially unavailable, verify that /health/live returns 200, /health/ready returns 503 and the home page returns a branded 503. Restore that disposable database; normal GET requests after cooldown should recover, then /health/ready should report 200. Restore the environment variable afterward (`Remove-Item Env:Availability__UseOnDemandRecovery`). Do not interrupt the shared production database for a test.

Check that anonymous /admin still requires authentication and a signed-in listener cannot access it. Verify email/password, Google, GitHub, SMTP, protected media playback/range requests, playlists and artist uploads after recovery. Verify the health requests alone never run initialization. Check actual logs for the successful recovery message and no exposed credentials.

## Deployment checks

Merge the reviewed branch through develop to master. Confirm the exact master commit, build a clean Release from that version, and use the existing secure publish profile with PrivateUploads excluded and SkipExtraFilesOnServer enabled. Do not delete server files, change migrations, republish the UI worktree or add credentials to Git. Check /health/live for `azure-availability-v2` and the build value after publishing; use a normal GET before checking /health/ready. Verify the recorded build and startup log timestamp. Keep the previous known-good release available for rollback (no schema rollback is required).

Cold-start validation needs a real idle interval: close visitors, SSMS and any SQL probes, then check the portal for a paused database before visiting the homepage. Record recovery status and time; a 503 during resume is expected, persistent 500.30 is not. Repeat after overnight inactivity without manual restart. Check quota and App Service usage. Record both the SQL Activity Log and the application event log in the same time zone. Confirm the Login destination survives a resume. Do not submit a form twice.
