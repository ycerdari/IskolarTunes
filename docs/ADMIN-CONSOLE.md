# Admin console and demonstration guide

Visit `/admin` after signing in with an administrator account and completing the second factor. Admin pages use full navigation, a separate layout, no-store responses and no listener player. The appearance toggle uses the same browser preference as Discover. No database migration or new configuration is required for this branch.

## Walkthrough on a disposable database

Use generated QA identities and synthetic music. Avoid demonstrating changes against real student records. The Actions regression job creates an isolated database, an administrator with a random password, and a temporary artist. It tests the two-factor setup and recovery flow without retaining those credentials.

| Scenario | What to show | Expected result |
| --- | --- | --- |
| Overview | Follow each queue link and compare its count with eligible records | Confirmed applications with a submission appear first. Reports open with the corresponding queue and status. |
| Reports | Filter by title or report ID, preview two tracks, then close the preview | One audio control moves between tracks. Closing stops playback. Related cases include earlier decisions. |
| Takedown | Review a reported test track, provide a reason and confirm. Check Content, Studio and the audit log. | Editing is blocked while the hold is active. Restoring in Reports returns it to drafts. A separate publish action is required. |
| Accounts | Search by stage name and role, inspect a protected admin, then expand Transfer | Archived sources and active destinations have separate searches and pages. Changing the search resets selections. Cancel the final confirmation to avoid a transfer. |
| Catalogue | Filter tracks, include archives and move between pages. Archive and restore a test item. | The list retains the filter. Owner-deleted tracks and notes stay out of the catalogue. |
| Audit | Search by target ID or reason and choose Today | Results are newest first. Periods use Manila calendar days. |
| Public contact | Submit a synthetic privacy request without signing in, then filter Reports by Public inquiries | Staff can review the message. The inquiry alone never changes account access or removes content. |

## Reading the dashboard

- Each open report counts once. Duplicate reports about a song are linked for review. Public privacy and copyright inquiries share the tracks and inquiries queue.
- The graph counts account creation and logged administrative actions over seven Manila dates including today. One operation can write several actions. These are not unique users or listening totals.
- Database status describes the read that generated this page. The media count is outstanding file removal work. Neither is a continuous uptime, email or backup monitor.
- Public requests contain a reply address. Verify the request before disclosing information. Use the team's approved reply channel, then record the outcome without copying sensitive details into the audit note. Closing an inquiry does not send email.

## Verification

The branch runs JavaScript regressions, Debug .NET tests including a disposable SQL Server migration, and the running application HTTP suite. The latter renders six admin pages in Chrome in both themes, with standard and enlarged text. The browser harness uses temporary copies of server-rendered pages without hidden form fields or cookies. It blocks external loads and form submission. Actual form submissions run separately against the loopback test server.

The independent Release job requires the configured Six Labors license. A passing Debug run does not establish Release readiness. This workflow does not deploy or merge.
