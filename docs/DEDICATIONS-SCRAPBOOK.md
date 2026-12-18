# Dedications — Scrapbook Blackboard (feature branch)

## Routes

- `GET /dedications` — full-page board. The Discover homepage keeps its existing board integration.
- `GET /dedications/wall?filter=for-you|public|mine|archived&search=...&sort=recent|oldest` — dynamic board partial (authenticated).
- `GET /dedications/compose` — creation editor.
- `GET /dedications/edit/{id}` — owner-only editor.
- `GET /dedications/duplicate/{id}` — owner-only copy of the note as a **draft**, not a new post.
- `GET /dedications/details/{id}` — owner or permitted viewer.
- `POST /dedications/create` — retains the existing five-per-hour anti-spam limit and artist permissions.
- `POST /dedications/update/{id}`, `POST /dedications/archive/{id}`, `POST /dedications/delete/{id}` — authenticated, anti-forgery validated, owner-only.
- `POST /dedications/report` — retains moderation/reporting.

## Functionality

- Design presets: **notebook**, **torn**, **sticky**, **tag**, **label**, **grid**.
- Paper colors: **cream**, **pink**, **blue**, **sage**, **yellow**, **lilac**.
- Lettering: **diary**, **notebook**, **script**, **marker**, **typewriter**.
- Decorative stickers: hearts, stars, sparkles, music notes, flowers, coffee or none.
- Live preview renders plain text (not user-authored HTML).
- Personal board: edit, duplicate, archive, restore, delete.
- Public board shows public notes only. The For You board includes public notes and one's own private notes.
- `Private` notes are only readable by the owner. `Unlisted` notes aren't listed publicly and can be read from a direct link by a signed-in viewer. Direct links use `/dedications?note={id}&key={shareToken}` with a random 32-character token. A predictable note ID alone does not provide access to an unlisted note.
- Only public posts create recipient dedication notifications.
- Owner delete is a **soft deletion** via `OwnerDeletedAt`; non-owners cannot delete notes. Deleted notes are excluded from standard queries and both boards. Historical rows remain for moderation/audit.

## Schema and rollout

The EF Core migration `20261217230300_AddDedicationScrapbook` adds design, privacy, archive, update timestamp and owner-deletion columns to `Dedications`. Older rows receive `Public`, `notebook`, `cream`, `diary` and `heart` defaults.

**Before deployment:** take a database backup and test schema migrations against a non-production SQL Server database. On a configured development machine run:

```bash
dotnet ef database update
dotnet test tests/IskolarTunes.Tests/IskolarTunes.Tests.csproj
node --test tests/dedications.test.js tests/dedications-scrapbook.test.js
dotnet build -c Release
```

Confirm signed-in note creation, private/unlisted links, unauthorized ownership attempts, permanent removal from public visibility after deletion, and navigation without interrupting the persistent audio player. Do not deploy the branch until this verification is completed.

## Notes

- Existing length restrictions still apply: recipient 40 chars, sender 40 chars, message 140 chars.
- The scrapbook intentionally uses reusable CSS shapes and no watermarked stock imagery.
- The desktop visual is inspired by taped/pinned school notes; the layout reflows on narrow screens and respects reduced-motion preferences.
- This feature branch targets `develop` and makes no production deployment or `master` changes.
