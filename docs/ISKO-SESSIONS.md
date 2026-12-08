# Isko Sessions — independent branch 09

Base: original v2 with UI-v2 changes, plus the reusable persistent header/drawer (included). No dependency on prior feature controllers. Open `/isko-sessions` while signed in.

## Workflow
- Administrators publish verified university performance calls using an official title, predefined event category and two Manila dates. The application deadline is inclusive, precedes the event, and is no earlier than today; event must be within 366 days.
- Approved artists apply with one of their own eligible public, non-explicit tracks (up to 200 options). Duplicate applications are prevented by the composite primary key. Admins listen to still-eligible audition tracks in the existing docked player and accept or decline pending applications until the event date. Artists see their own decisions and may withdraw pending/accepted applications through the event date.
- Admins can close the opportunity, which prevents new auditions and decisions. Closure is final and existing decisions remain visible. Only open calls accepting applications appear on the board (max 100). There is no organizer role, event ticketing, physical venue information, direct messaging, contact-sharing or automatic notifications. Approved artists and admins use the existing identity policies.

## Database
Generate locally after a successful build: `Add-Migration AddIskoSessions`. Expect two new tables, `IskoSessions` and `SessionAuditions`, with user and event foreign keys, composite application key and rowversion fields. TrackId is a soft reference, checked against public eligible owned tracks whenever used; deleting a track does not block existing deletion flows. User deletion cascades to auditions; personal data export includes the user's own auditions. No changes to prior migrations. Use a branch-specific development database when possible, configure both runtime secrets and design-time connection consistently, back up the database and run `Update-Database`. Independent migration snapshots require reconciliation when integrating branches.

## Acceptance checks
- Anonymous access requires sign-in. Listener cannot post, audition or decide. Unapproved artists cannot audition. Only administrators can publish, close and decide. POST actions require antiforgery token.
- Valid event published, invalid/past dates rejected; deadline inclusive; closed/expired event absent from board. Filter categories and empty state work.
- Artist can submit own eligible track only; duplicate application rejected; another user's track, unlisted/draft/deleted/explicit tracks rejected. Concurrent submit/close and decisions protected by rowversion.
- Admin can listen, decide, and cannot accept an unavailable audition track. Artist sees only own auditions and can withdraw. Users cannot withdraw another artist's audition.
- Account deletion removes auditions and export includes only own applications. Sticky header/drawer, themes and mobile layout remain functional.

## Limitations
No organizer self-service, event location or contact fields, messaging, edit/reopen, performance schedule or notifications. Multiple artists can be accepted. Track availability can change after acceptance; existing acceptance remains historical. Closed calls do not automatically change pending statuses. The feature does not automatically verify institutional approval of an admin's event title. Full .NET/Razor compilation and SQL Server integration need local testing. Shared files may need merging, not wholesale replacement, if develop has changed.
