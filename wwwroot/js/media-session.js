(function () {
    'use strict';
    const player = window.itPlayer;
    if (!player) return;
    const key = 'it-active-audio';
    // Only the tab with audible playback should keep writing resume checkpoints.
    // No track, account or playback details are sent to other tabs.
    let channel;
    try {
        channel = new BroadcastChannel(key);
        channel.onmessage = event => { if (event.data === 'playing') player.yieldPlayback(); };
    } catch (_) {
        window.addEventListener('storage', event => {
            if (event.key === key && event.newValue) player.yieldPlayback();
        });
    }
    window.addEventListener('player:audible', () => {
        try {
            if (channel) channel.postMessage('playing');
            else { localStorage.setItem(key, '1'); localStorage.removeItem(key); }
        } catch (_) { /* Storage may be disabled. */ }
    });

    // Browsers may redact device IDs. Never request microphone permissions.
    const devices = navigator.mediaDevices;
    if (devices?.addEventListener && devices.enumerateDevices) {
        let outputs = new Set();
        async function checkDevices() {
            if (document.hidden) return;
            try {
                const all = await devices.enumerateDevices();
                const next = new Set(all.filter(d => d.kind === 'audiooutput' && d.deviceId).map(d => d.deviceId));
                if (player.isPlaying() && Array.from(outputs).some(id => !next.has(id))) {
                    player.pause();
                    player.notice('Audio output disconnected. Press Play to resume.');
                }
                outputs = next;
            } catch (_) { /* Some devices only support OS audio interruptions. */ }
        }
        devices.addEventListener('devicechange', checkDevices);
        document.addEventListener('visibilitychange', checkDevices);
        checkDevices();
    }

    const session = navigator.mediaSession;
    if (!session) return;
    const handlers = {
        play: player.play, pause: player.pause,
        stop() { player.pause(); player.seekTo(0); },
        nexttrack: player.next, previoustrack: player.previous,
        seekbackward: e => player.seekBy(-(e.seekOffset || 10)),
        seekforward: e => player.seekBy(e.seekOffset || 10),
        seekto: e => player.seekTo(e.seekTime)
    };
    for (const [name, handler] of Object.entries(handlers)) {
        try { session.setActionHandler(name, handler); } catch (_) { /* Optional OS action. */ }
    }

    const coverUrl = document.getElementById('itPersistentPlayer').getAttribute('data-cover-url');
    function sync() {
        const track = player.getCurrentTrack();
        const active = track && player.getPlaybackPosition().trackId;
        session.playbackState = !active ? 'none' : player.isPlaying() ? 'playing' : 'paused';
        if (!window.MediaMetadata) return;
        try {
            if (!active) session.metadata = null;
            else if (player.isPrivate()) session.metadata = new MediaMetadata({ title: 'IskolarTunes' });
            else session.metadata = new MediaMetadata({
                title: track.title || 'IskolarTunes', artist: track.artist || '',
                album: track.album || player.source() || '',
                artwork: track.hasCover ? [{ src: new URL(coverUrl + track.id, document.baseURI).href }] : []
            });
        } catch (_) { session.metadata = null; }
    }

    function position({ detail: p }) {
        if (!session.setPositionState) return;
        try {
            if (!p.trackId || !p.duration) session.setPositionState();
            else session.setPositionState({ duration: p.duration, position: p.seconds, playbackRate: p.playbackRate });
        } catch (_) { /* Optional position API. */ }
    }
    window.addEventListener('player:changed', sync);
    window.addEventListener('player:progress', position);
    sync();
})();
