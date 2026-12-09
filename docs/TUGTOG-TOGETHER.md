# Tugtog Together — feature/artist-collaboration

Independent patch for the supplied IskolarTunes v2 + UI v2 baseline. Includes the shared persistent header and hamburger drawer; no dependency on Phase 1 controllers or services. Route: `/collaborations` (signed-in users).

## Scope
- Approved artists select a role, genre and project type from fixed catalogues; new requests start Pending.
- Administrator visits `/collaborations` to approve/reject pending requests or close listings. Only open listings from active approved artists appear in the board.
- Approved artists can apply once per request, except their own. Owner can accept/decline pending responses while the request is open. Applicant can withdraw pending or accepted responses; owner can close a pending/open request. Multiple accepted applications are allowed. Closing does not erase response history.
- No private messages, contact details, free-text requests, external links, file exchange, payments, scheduling or automatic publishing/co-crediting. Only stage names displayed; applicants visible to the request owner, not the board. Existing account export/deletion is extended. Account transfer does not transfer collaboration ownership or responses.
- Board shows at most 100 matching listings (role/genre filter). Ten pending/open listings per creator is a best-effort limit, not concurrency-enforced. SQL Server rowversion protects decisions and closing; unique composite key prevents duplicate responses.

## Install
Create branch from develop. Apply the included patch after `git apply --check`, or merge/copy the matching files. Do not overwrite teammate changes. If shared drawer already exists, preserve it; the supplied drawer files are identical to the earlier drawer update. Build first. In Package Manager Console, `Add-Migration AddArtistCollaborations`; inspect for two new tables and no unrelated changes. Use a separate LocalDB database for this independent branch if possible (configure runtime user secrets and design-time migration connection to same DB). If using the existing development DB, back it up, ensure intended database and existing migration state, and avoid applying migrations from independent branches indiscriminately. Run `Update-Database` with appropriate connection. Merge migration snapshots carefully at integration; regenerate a new integration migration if necessary rather than deleting applied migrations. No migration is shipped.

## Acceptance tests
1. Build, generate migration, verify SQL Server schema; run `dotnet test tests/IskolarTunes.Tests/IskolarTunes.Tests.csproj`.
2. Sign in as an approved artist; create a request. Check pending listing is absent from another account's board.
3. Sign in as admin; approve. Check board filters and stage name. Reject another pending request and close an open listing.
4. Sign in as another approved artist; apply. Duplicate and self-application rejected. Listener-only accounts cannot submit/apply.
5. Owner sees applicant stage name, accepts or declines; other users cannot decide. Applicant can withdraw; closed request blocks new applications/decisions.
6. Suspended or archived owners disappear from board; inactive applicants not shown to owner. Test direct POST without antiforgery token and unauthorized access. Test concurrent actions and export/delete on disposable accounts.
7. Verify drawer order, sticky header, mobile layout, theme, keyboard, and regular music playback. Forms use full-page POST/redirect, which can interrupt playback.

## Verification limits
Existing JS tests run against supplied sources. New C# rule tests supplied but not executed: no .NET SDK or SQL Server in the preparation environment. Full MVC/Razor, database, authentication, and browser runtime must be tested locally. No remote branch was created or pushed.
