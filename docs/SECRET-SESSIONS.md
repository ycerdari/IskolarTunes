# Secret Sessions

Secret Sessions brings a Listening Room and Vinyl Atelier to the existing IskolarTunes player. Keep the discovery gesture out of public navigation, onboarding and release banners.

## Find the room

Sign in and start a track on Discover. On the Dedications board, hold the small record in the upper right for two seconds or activate it three times in quick succession. The same button works with Enter or Space. After the first visit, the record beside **Your Library** opens the room directly on this browser for this account. Clearing site data hides the shortcut again. The board also works with an empty queue.

## Listen and design

- **Listen** keeps the IskolarTunes queue and playback position. Drag around the record to scrub, tap the arm to play or pause, drop it on a groove to seek, or move it to the rest to pause. The black dial changes music volume. The footer provides keyboard controls and the sound panel includes a sleep timer when available in the player.
- **Atelier** offers 20 disc designs, five decks and 16 rooms. Adjust pigments, grooves, surface, hardware and lamp, then pick the label shape, font, stamp and text. Tap the sleeve to turn it over. Upload a JPEG, PNG or WebP up to 6 MB and 24 megapixels. Photos are resized and re-encoded locally to JPEG. A song cover is a live fallback and may change with the current track.
- **Room** includes lighting, weather, song suggestions and local time. Ambience is optional synthesized rain, surf or wind, off by default. Reduced motion or Still mode suspends rotation and weather. The room illustrations share one locally served WebP atlas. There are no third-party image requests.
- **Shelf** saves up to 24 records per account, subject to a total document limit of 4 million characters. Mark favorites, filter collections or update an existing record. Use **Save a copy** to keep both versions. Linked songs and queues store up to 200 IDs. Playback resolves available public tracks again. On a conflicting save, reload and review the shelf before trying again. The draft remains available.
- **Export** downloads a sleeve, record or scene PNG without audio. **Use for dedications** makes a vinyl sticker available on this browser. Explicitly choose it when composing a dedication. It replaces the regular sticker and includes only the disc, deck, room and two pigment colors. The dedication carries its own text, linked song and visibility settings. An eligible reader can select **Open vinyl**.

## Runtime and data

The signed-in layout loads a small discovery module. Studio modules, styles, artwork and the account shelf are requested on entry. Closing the modal releases the room animation and ambient audio while music continues in the site player.

A browser draft can contain a photo and note. Browser storage is scoped by listener ID and is not an encrypted vault. Use private listening to skip automatic draft storage and song linking. Explicit account saves still persist while private listening is on. The unlock and chosen sticker are separate device preferences.

The authenticated GET and anti-forgery-protected POST at `/secret-sessions/shelf` use the signed-in identity as the owner. A revision mismatch returns HTTP 409. The server stores a private JSON document with a unique ID, title and format version for each record. Keep the preset order in `design.js` stable for v1. Existing dedication stickers use their original values.

## Local verification

Use the repository's .NET 11 setup with a disposable local SQL Server configuration. Check the target connection before applying migration `20261219000100_AddSecretShelves`. It adds one table keyed to AspNetUsers with cascade deletion. Rolling the migration back drops all saved shelves. The feature switch `SecretSessions__Enabled=false` disables the launcher and shelf endpoints without deleting saved records.

```sh
dotnet ef database update
dotnet test tests/IskolarTunes.Tests
node --test tests/*.test.js
```

Check both discovery gestures and the Library shortcut after partial navigation. Verify pause, queue navigation, seek, mute, timer, mobile layout, reduced motion and exit during playback. Save a photo record, reload on a second tab, change the first tab's shelf and attempt a stale save from the second. Confirm that it prompts for reload and keeps the draft. Switch accounts and verify the other shelf is empty. Send a vinyl sticker in a test dedication and confirm that the original photo, collection and sleeve note stay private.
