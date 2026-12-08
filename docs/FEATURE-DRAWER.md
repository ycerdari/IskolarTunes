# Shared feature drawer and sticky listener header

## Installation
This update replaces the previous Music Passport navigation dropdown. It is also self-contained on the UI v2 baseline. Copy the files inside the archive's `IskolarTunes` folder into the existing project folder, preserving subfolders. Review and merge rather than blindly overwriting any locally modified shared views. The included `feature-drawer.patch` is based on the previous Music Passport navigation; if the Git repository root contains Controllers, Views and wwwroot directly, use `git apply -p2 --check feature-drawer.patch`, then `git apply -p2 feature-drawer.patch`. If the repository root contains an IskolarTunes subfolder instead, use normal `git apply --check` and `git apply`. No database migration is required.

## Behavior
- Header stays at the top during listener-page scrolling, with normal document flow to avoid overlaying the start of content.
- Search, settings shortcut, theme switch, hamburger, profile (desktop, signed in). Settings remains available in the profile menu on phones.
- One right-side drawer with ten registered feature names. Only features with a routable Index action are linked; others show Coming soon.
- Native modal dialog provides keyboard focus containment and Escape dismissal. Close button, backdrop click (when backdrop is visible), or feature selection dismiss the drawer. Normal data-nav navigation remains intact.
- At narrower widths, search moves to a separate row; existing mobile bottom tabs remain, and notifications remain reachable. Signed-out users retain login/register links via the mobile bottom bar.
- Uses current theme tokens and respects reduced motion. No new packages or database changes.

## Local acceptance checks
Build and run, then scroll Discover and a feature page; verify the header stays visible. Open hamburger and test the close button, Escape, outside click, links, current page marker, dark mode, mobile viewport, existing search/profile/notifications, and playback across partial navigation. If a feature is absent in an independent branch it should show Coming soon.

## Validation limits
Static Chromium fixture checks exercised the shared header and dialog with the actual CSS and new JS, but used representative rendered links rather than executing ASP.NET Razor. Full .NET compilation and application-level integration must be verified locally. The listener _Layout is updated; standalone authentication, settings and studio layouts are not changed.
