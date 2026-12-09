# Profile, account security, Studio and admin improvements

Branch: `feature/profile-account-admin-polish`, based on `develop` at `691f92d`.

## Listener profile pictures

Open **Your profile → Edit profile → Profile picture** to choose, preview, save or
remove a picture. The editor accepts square JPG, PNG and WebP images with equal
width and height. There is no required minimum resolution; files may be up to
5 MiB and 4096 × 4096 pixels. Rectangular files receive an inline explanation.
The picture is saved separately without clearing other unsaved profile fields.
Ordinary form submissions also work without the preview script.

`ListenerPhotoService` checks the actual format and decoded dimensions, takes
one frame, applies image orientation, scales pictures larger than 512 × 512,
and writes a PNG without embedded metadata. A failed replacement preserves the
previous image. The current user's ID determines an opaque filename, and all
uploads stay in `PrivateUploads/listener-photos`, alongside the app's existing
private upload folders. Include this folder in the same persistent storage and
backup arrangement as the other private uploads.

The picture appears on the listener profile and profile-menu avatar. Removing
it restores the initial. The image endpoint requires authentication, respects
the existing **Only me** profile setting, hides suspended/archived accounts,
and uses private, non-stored responses. Upload and remove endpoints use the
signed-in account and anti-forgery validation. Account deletion cleans up its
picture after the account transaction succeeds.

No database migration or new package is needed.

## Manage your account and two-factor authentication

The Identity Manage pages now share a maroon account header, grouped navigation,
an active gold marker and a readable content panel. The navigation adapts to
small screens, and forms use labels above their inputs to avoid the overlapping
placeholders shown in the previous password form.

Two-factor authentication separates its current status, authenticator setup,
recovery codes and other security options. Setup uses three numbered steps,
a QR code and a manual key. Disable/reset confirmations, recovery-code pages,
email, passwords and linked accounts follow the same layout. Identity PageModels,
POST handlers, token checks and QR initialization remain in place. Email
verification has its own form so a blank new-email field does not block it.

## Studio upload

The **Choose file** control uses flex alignment to center its text horizontally
and vertically within the existing 44 px button. File selection, drag-and-drop
and the rest of the upload form retain their existing behavior.

## Admin Page

The profile menu has one **Admin Page** link for administrators. `/admin` now
opens a themed overview with live totals and four main destinations:

- Manage accounts
- Artist applications
- Content reports
- Manage content

The overview highlights active accounts, pending artist applications and open
reports. Catalogue shortcuts open tracks, releases, playlists, folders and
dedications. Content totals include archived items, and their links select
**Include archived** to match. Pending application totals use the same active
account eligibility as the existing review queue.

Each management page includes consistent navigation back to Admin Page and to
the other areas. Existing admin authorization and management actions are retained.

## Verification

Checked on 2026-12-09 with .NET SDK 11.0.100:

- Debug build, including Razor views: passed.
- C# tests: 104 passed; JavaScript tests: 32 passed.
- Actual HTTP checks: image validation, replacement, privacy, owner-only changes,
  anti-forgery enforcement and administrator access passed.
- Browser checks: picture preview/save/remove and preservation of unsaved text;
  centered Studio button; admin destinations/menu; account forms and QR setup;
  TOTP enrollment, recovery-code replacement and disabling 2FA passed.
- Light/dark layouts were checked at desktop, tablet and phone widths, including
  320 px for the profile editor and account pages. The responsive Settings fix
  also covers dynamically added social-link controls.

The build retains the existing ImageSharp license warning. Browser checks used
the app's system-font fallback when external Google Fonts were unavailable.

Run the project checks with .NET 11:

```sh
dotnet test tests/IskolarTunes.Tests/IskolarTunes.Tests.csproj
node --test tests/*.test.js
```

The added service tests cover square images of different sizes and formats,
normalization, invalid replacement preservation, dimension/file-size limits,
profile privacy, account status, isolated removal and safe storage names. Admin
tests cover pending-account eligibility and archived content/report totals.

For browser verification, use local test accounts and check:

1. Preview and save a square picture while another profile field is unsaved;
   confirm that field keeps its value. Refresh the profile and menu avatar.
2. Reject a rectangle or corrupt/oversized file, keep the existing picture,
   then remove it and confirm the initial returns.
3. Verify that another account cannot load a private profile's picture and
   cannot edit someone else's picture. Requests without anti-forgery tokens fail.
4. Visit account email/password and two-factor setup, enable/disable and recovery
   pages. Confirm forms, validation, QR rendering and navigation work.
5. Check Studio's Choose file control and the new admin overview in light and
   dark themes at desktop and phone widths. Follow every admin destination and
   confirm ordinary listeners cannot access admin routes.

Browser checks use an isolated SQLite fixture with fake users; production
continues to use the project's configured SQL Server database. No production
accounts, email services or deployment settings are changed.
