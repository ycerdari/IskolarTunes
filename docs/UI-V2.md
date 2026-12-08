# UI v2 — "Biyahe Print"

Redesign of the whole listener and Studio UI. The brand (maroon `#800000`, gold `#F2B705`, the vinyl, the
jeepney journey) is unchanged. What changed is how it is drawn: print and transit signage instead of
rounded SaaS cards.

## Principles

1. **One page frame.** Every page sits in `.it-main` (`--it-page-w`, `--it-gutter`). Do not add a page-level
   `max-width` / `margin: 0 auto` container; pages used to start at 48, 123, 143, 160 and 270 px.
2. **Hard rules, not boxes.** Sections start with a 2 px rule (`.it-h2`, `.it-section-head`). Lists are ruled
   rows. Cards (`.it-card`) are for content that is genuinely a panel, and use `--it-r-md`.
3. **One dominant pill per view.** `.it-pill` is the primary action (go / play / save). `.it-pill-ghost` is a
   rectangle (`--it-r-sm`) for secondary actions. Row actions are text links. Chips are only for filters.
4. **Covers are never blank.** Cover art without an image uses the sleeve system: `.it-art.it-g0`–`it-g4`
   (`--sleeve-0`–`--sleeve-4`). Table placeholders use the same variables.
5. **Type.** `--it-font-display` (Barlow Condensed) for titles, kickers, numerals and labels, uppercase for
   signage. Inter for body and controls. `--it-font-hand` (Caveat) only on dedication notes. Meta text is 14 px
   or larger; 12–13 px is for timestamps and uppercase kickers only.
6. **Gold is a marker, not body text, on the light theme.** Use it for underlines, active tabs, dots and fills.
7. **Touch targets are 44 px** on every control that is tapped (header, dock, chips, row actions).

## Tokens (site.css, top of file)

`--it-bg --it-sf --it-ln --it-rule --it-tx --it-mu --it-pb --it-pt --it-ac --it-hl --it-gold --it-gold-ink`
`--it-hero-*` (hero and collection banners) `--it-r-xs/sm/md/lg` `--it-page-w --it-gutter --it-dock-h --it-nav-h`
Old token names still exist, so page CSS written for v1 keeps working.

## Structure changes

* **Header:** brand, tabs (Discover, Tracks, Browse, Library), search, theme, settings, avatar. "Browse
  catalogues" is now the Browse tab. Tabs are text with a gold underline.
* **Player:** a docked bar (`.it-player-bar`) instead of a floating pill. The seek bar is a dashed road that
  fills solid. Below 768 px it is a two-row mini player above the new bottom tab bar (`.it-bottom-nav`); volume,
  shuffle, previous and repeat are hidden there (hardware volume; the journey card keeps shuffle/previous).
* **Mobile bottom tab bar:** Discover, Tracks, Browse, Library, You (Log in / Sign up when signed out).
* **Genres:** a ruled timetable instead of gradient tiles. **Shelf:** horizontal and scrollable.
* **Collections, Artist, Track details, Profile:** share the `.it-hero` frame and `.it-stats` figures.
* **Studio:** the four stat cards are one ledger strip; the sidebar uses a gold tick for the active page.

## Behaviour fixes shipped with it

* Search history no longer records every keystroke. Live results never write history; a search is saved after the
  field is left alone for 1.5 s or on submit, and a search that only extends/trims the previous automatic entry
  replaces it (`wwwroot/js/search.js`, `tests/search.test.js`).
* The footer and last content are no longer covered by the player (`.it-footer` reserves the dock height).
* Shelf cards no longer sit at different heights (buttons centre their content; `.it-shelf` is now a top-aligned
  column).
* Library shows its empty-state notice below the default Liked songs row instead of above it.
* Demo dedications are seeded as names ("future me") because the wall prints "Para kay {ToName}"
  (`Data/DatabaseSeeder.cs`; existing demo rows are updated on next start).
* The mobile bottom bar follows SPA navigation (`site.js`).

## Fonts

`_Layout`, `_StudioLayout`, `_AuthLayout`, `_SettingsLayout` now request Barlow Condensed, Caveat and Inter from
Google Fonts (same hosts as before, so the CSP is unchanged). Every stack has a system fallback.

## Copilot rules (paste into `.github/copilot-instructions.md` if you want Copilot to stay on-system)

* Use the tokens in `site.css`; never hard-code colours except inside the sleeve gradients.
* New pages go inside `.it-main`; no page-level `max-width`.
* One `.it-pill` per view; secondary actions are `.it-pill-ghost` or text links.
* Cover art uses `.it-art` + `.it-g{id % 5}`; never an empty gradient box.
* Titles and numerals use `var(--it-font-display)`; body stays Inter at 16 px, metadata ≥ 14 px.
* Interactive controls are at least 44 × 44 px.
