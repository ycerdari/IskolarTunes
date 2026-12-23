(function () {
    'use strict';
    const player = window.itPlayer;
    if (!player) return;
    const key = 'it-active-audio';
    // Only the tab with audible playback should keep writing resume checkpoints.
    // No track, account or playback details are sent to other tabs.
    let channel, blind;
    function yieldPlayback() {
        if (blind && !blind.paused) blind.pause();
        player.yieldPlayback();
    }
    function signalPlayback() {
        try {
            if (channel) channel.postMessage('playing');
            else { localStorage.setItem(key, '1'); localStorage.removeItem(key); }
        } catch (_) { /* Storage may be disabled. */ }
    }
    try {
        channel = new BroadcastChannel(key);
        channel.onmessage = event => { if (event.data === 'playing') yieldPlayback(); };
    } catch (_) {
        window.addEventListener('storage', event => {
            if (event.key === key && event.newValue) yieldPlayback();
        });
    }
    window.addEventListener('player:audible', () => {
        // A crossfade can promote an off-document audio element to primary playback.
        if (blind) {
            blind.pause();
            blind = null;
            if (session) sync();
        }
        signalPlayback();
    });
    // The hidden artist and the last regular song must stay out of device controls during a preview.
    document.addEventListener('play', event => {
        if (event.target?.id === 'itUnheardAudio') {
            blind = event.target;
            signalPlayback();
        } else if (blind && event.target?.id === 'audio') blind = null;
        else return;
        if (session) sync();
    }, true);
    for (const type of ['pause', 'ended', 'error']) {
        document.addEventListener(type, event => {
            if (!blind || event.target !== blind) return;
            if (type !== 'pause') blind = null;
            if (session) sync();
        }, true);
    }
    window.addEventListener('it:before-swap', () => {
        if (!blind) return;
        blind.pause();
        blind = null;
        if (session) sync();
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
                if ((player.isPlaying() || (blind && !blind.paused)) && Array.from(outputs).some(id => !next.has(id))) {
                    if (blind) blind.pause();
                    else player.pause();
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
    // Chromium on Linux drops the MPRIS offset when it dispatches relative
    // Media Session actions. Let the audio element apply the native offset.
    const browser = navigator.userAgentData;
    const nativeSeek = browser?.platform === 'Linux' && !browser.mobile &&
        browser.brands?.some(item => item.brand === 'Chromium');
    for (const [name, handler] of Object.entries(handlers)) {
        if (nativeSeek && (name === 'seekbackward' || name === 'seekforward')) continue;
        try {
            session.setActionHandler(name, event => {
                if (!blind) return handler(event);
                if (name === 'play') {
                    blind.play().catch(() => player.notice('Use the Unheard player to resume.'));
                } else if (name === 'pause' || name === 'stop') {
                    blind.pause();
                    if (name === 'stop') blind.currentTime = 0;
                } else if (name.startsWith('seek') && Number.isFinite(blind.duration)) {
                    const value = name === 'seekto' ? event.seekTime :
                        blind.currentTime + (event.seekOffset || 10) * (name === 'seekbackward' ? -1 : 1);
                    if (Number.isFinite(value)) blind.currentTime = Math.max(0, Math.min(blind.duration, value));
                }
            });
        } catch (_) { /* Optional OS action. */ }
    }

    const coverUrl = document.getElementById('itPersistentPlayer').getAttribute('data-cover-url');
    function sync() {
        if (blind) {
            session.playbackState = blind.paused ? 'paused' : 'playing';
            try { session.metadata = window.MediaMetadata ? new MediaMetadata({ title: 'Unheard', artist: 'IskolarTunes' }) : null; }
            catch (_) { session.metadata = null; }
            try { session.setPositionState?.(); } catch (_) {}
            return;
        }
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
        if (blind || !session.setPositionState) return;
        try {
            if (!p.trackId || !p.duration) session.setPositionState();
            else session.setPositionState({ duration: p.duration, position: p.seconds, playbackRate: p.playbackRate });
        } catch (_) { /* Optional position API. */ }
    }
    window.addEventListener('player:changed', sync);
    window.addEventListener('it-prefs', sync);
    window.addEventListener('player:progress', position);
    sync();
})();
