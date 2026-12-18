# Guest discovery

Anonymous GETs for Discover, Tracks, track details, Browse, artist details and Search use a limited track projection. An artist appears only through eligible songs. Guests see public, non-explicit, rights-confirmed tracks from approved active artists. Each cover and preview request checks visibility again. Playback queues, originals, saves, follows and listening history still require sign-in.

## Approving a preview

Development seed songs use a four-second synthetic excerpt. Real uploads have no guest audio by default. Only publish an excerpt with permission for public preview. An operator can place a separately prepared clip in the private media root under `guest-previews/<audio-key>.pcm`. The key is the 32-character generated filename stem of the current recording, without its extension. Use mono signed 16-bit little-endian PCM at 22,050 Hz without a header. For example, to convert an already approved excerpt locally, run

```sh
ffmpeg -i approved-excerpt.wav -t 20 -ac 1 -ar 22050 -f s16le excerpt.pcm
```

Rename the result to match the key before placing it in the private folder. Keep the original recording in its existing protected location. The endpoint wraps the excerpt as WAV and returns at most 20 seconds or half the stored song duration, whichever is shorter. Songs of five seconds or less have no preview. Removing the excerpt revokes future requests. Replacing the original generates a different key, so remove the old excerpt and approve any replacement separately. Already downloaded excerpts cannot be recalled.

## Guest interface

The anonymous MVC routes use `Views/Shared/_GuestLayout.cshtml`. The header starts in light mode when there is no saved theme. Guests can switch themes using the same preference as the rest of IskolarTunes. A player opens beside the shelves above 950 CSS pixels and along the bottom on smaller screens. Close it with the X button or Escape. No database migration is required.

Discover ranks up to six eligible recordings by plays over the last seven days, then publication date and track ID. A separate query lists distinct eligible artists. Selecting a college filters the whole eligible catalog, including recordings outside the first six. Guest portrait requests repeat the eligibility check and use private, no-store responses. Missing portraits use initials. Selecting a locked cover opens login with a return path to that track. The preview player skips locked tracks and shows the duration of the approved file.

## Sample collection

When the public catalog is empty, Discover uses six original 30-second instrumentals in `wwwroot/guest-sampler`. A fresh Development database with the five standard synthetic recordings also shows this sampler. Sample artist names and portraits are illustrative. They do not create users, write history, change artist profiles or enter the public track rankings. Open the sample collection dialog to reach the full catalog. The regular Tracks, Browse and Search routes continue to use the database. The first eligible upload switches Discover to database results.

Keep private audio and uploaded artist photos outside the web root. Only the six included public music samples belong in the sampler directory. The guest stylesheet uses the existing PUP banner, Bodoni Moda and orbit mark, alongside the approved cover and portrait sheets, record artwork, DM Sans and Phosphor icons. Font and icon notices are included alongside the assets.

## Local verification

1. Launch the Development app against a disposable seeded database and visit the home page in a signed-out browser. At 1487 × 1058 the page should show six covers, six portraits and the registration bar.
2. Select **Play a preview**. Check that the vinyl panel opens with five covers visible, that the sixth is reachable and that the registration bar returns when you close the panel.
3. Try pause, seek, next, previous, search, artist selection and college filters. Check that changing colleges while listening keeps the current preview running.
4. Verify that a real track with an approved clip plays the expected excerpt. Check that tracks without a clip direct guests to login, and that the original recording, library and queue remain protected.
5. Confirm the signed-in page still uses the regular listener player. Run the .NET and JavaScript suites and the guest checks in `tests/application-launch-smoke.py` against the isolated QA database.
