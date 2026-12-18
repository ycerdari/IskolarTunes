# Guest discovery

Anonymous GETs for Discover, Tracks, track details, Browse, artist details and Search use a limited track projection. An artist appears only through eligible songs. Guests see public, non-explicit, rights-confirmed tracks from approved active artists. Each cover and preview request checks visibility again. Playback queues, originals, saves, follows and listening history still require sign-in.

## Approving a preview

Development seed songs use a four-second synthetic excerpt. Real uploads have no guest audio by default. Only publish an excerpt with permission for public preview. An operator can place a separately prepared clip in the private media root under `guest-previews/<audio-key>.pcm`. The key is the 32-character generated filename stem of the current recording, without its extension. Use mono signed 16-bit little-endian PCM at 22,050 Hz without a header. For example, to convert an already approved excerpt locally, run

```sh
ffmpeg -i approved-excerpt.wav -t 20 -ac 1 -ar 22050 -f s16le excerpt.pcm
```

Rename the result to match the key before placing it in the private folder. Keep the original recording in its existing protected location. The endpoint wraps the excerpt as WAV and returns at most 20 seconds or half the stored song duration, whichever is shorter. Songs of five seconds or less have no preview. Removing the excerpt revokes future requests. Replacing the original generates a different key, so remove the old excerpt and approve any replacement separately. Already downloaded excerpts cannot be recalled.
