(function () {
    'use strict';
    window.itPersistentPlayer = true;

    // ===== Persistent Player Module =====
    // Global player that works across all pages via partial navigation

    // State: { queue, index, playing, shuffle, repeat } saved to localStorage
    // queue items: { id, title, artist, college, duration, genre, liked, likes, hasCover }

    var DEFAULTS = {
        autoplay: '1', rep: '0', xfade: '0', gapless: '0', norm: '0',
        eq: '0', mono: '0', showpnl: '0', keyson: '1', announce: '1',
        priv: '0', spin: '1', rmot: '0'
    };

    var state = {
        queue: [],
        index: 0,
        playing: false,
        shuffle: false,
        repeat: '0'
    };

    var playerRoot = document.getElementById('itPersistentPlayer');
    if (!playerRoot) return;

    var listener = playerRoot.getAttribute('data-listener');
    if (listener === 'guest') return;
    var storageKey = listener ? 'it-player:' + listener : 'it-player';
    var prefsKey = listener ? 'it-prefs:' + listener : 'it-prefs';
    var yielded = false;
    var initialPrivacy = playerRoot.getAttribute('data-private');
    var privateSession = initialPrivacy === '1' || (initialPrivacy === null && pref('priv') === '1');
    var resumeAt = 0, lastSave = 0, sequence = 0;
    var normalOrder = [], unavailable = new Set();
    var retryTimer, attempts = 0, waitingOnline = false, noticeTimer;
    var stopAfter = false, sleepTimer, sleepEnd = 0, speed = 1, loopStart = null, loopEnd = null;
    var analyzer = null;
    var sourceName = '', sourcePlaylistId = null;
    var audioUrl = playerRoot.getAttribute('data-audio-url');
    var coverUrl = playerRoot.getAttribute('data-cover-url');
    var playUrl = playerRoot.getAttribute('data-play-url');
    var likeUrl = playerRoot.getAttribute('data-like-url');

    var audio = document.getElementById('audio') || new Audio();
    var spare = new Audio();
    var players = [audio, spare];
    players.forEach(function (a) { a.preload = 'none'; });

    var playing = false, failed = false, recordedFor = null;
    var repeatPreference = null;
    var panelOpener = null;
    var playbackStarted = false;

    var followingRoom = false;
    var crossing = false, fadeTimer = null, fadeGuard = null;
    var userVolume = 1, muted = false;
    var seeking = false, seekPreviewTime = null, draggedRange = null;
    // Transport intent and actual media flow differ during loading and stalls.
    var flow = 'paused', queueSeconds = 0, queueKnown = false;
    var waitingAt = null;
    function paintBuffer() {
        const bar = $('itFullSeek');
        if (!bar) return;
        let ranges = [];
        if (hasDuration() && audio.buffered) {
            for (let i = 0; i < audio.buffered.length; i++) {
                const a = Math.max(0, 100 * audio.buffered.start(i) / audio.duration);
                const b = Math.min(100, 100 * audio.buffered.end(i) / audio.duration);
                ranges.push('transparent ' + a + '%, #fff6 ' + a + '% ' + b + '%, transparent ' + b + '%');
            }
        }
        bar.style.setProperty('--hf-buffer', ranges.length ? 'linear-gradient(90deg,' + ranges.join(',') + ')' : 'none');
    }

    function setFlow(next) {
        if (flow === next) return;
        if (flow === 'waiting' && $('itPlaybackMessage')?.textContent === 'Buffering…') notice('');
        flow = next;
        waitingAt = next === 'waiting' ? audio.currentTime : null;
        if ($('sigDock')) $('sigDock').dataset.flow = next;
        if ($('acRouteStatus')) setText('acRouteStatus', routeStatus());
        window.dispatchEvent(new CustomEvent('player:flow', { detail: next }));
    }
    var listenedSeconds = 0, lastCurrentTime = null;

    // ===== Settings =====
    var prefCache = null;

    function pref(key) {
        if (!prefCache) {
            if (window.itPrefs) prefCache = window.itPrefs.read();
            else {
                try { prefCache = JSON.parse(localStorage.getItem(prefsKey)) || {}; }
                catch (e) { prefCache = {}; }
            }
        }
        var v = prefCache[key];
        return v === undefined || v === null ? DEFAULTS[key] : String(v);
    }

    // ===== Storage =====
    function isPrivate() { return privateSession; }

    function checkpoint() {
        return resumeAt || (audio.getAttribute('src') && !audio.ended ? audio.currentTime : 0) || 0;
    }

    function saveState() {
        if (yielded || isPrivate()) return;
        try {
            var data = {
                queue: state.queue.map(function (track) {
                    return {
                        id: track.id, title: track.title, artist: track.artist, genre: track.genre,
                        college: track.college, duration: track.duration, hasCover: track.hasCover
                    };
                }),
                index: state.index,
                shuffle: state.shuffle,
                repeat: state.repeat, normalOrder: normalOrder, seconds: checkpoint(),
                volume: userVolume, muted: muted, speed: speed, source: sourceName, playlistId: sourcePlaylistId
            };
            localStorage.setItem(storageKey, JSON.stringify(data));
        } catch (e) { }
    }

    function loadState() {
        var preferredRepeat = pref('rep');
        repeatPreference = ['0', '1', '2'].indexOf(preferredRepeat) >= 0 ? preferredRepeat : '0';
        state.repeat = repeatPreference;
        try {
            if (isPrivate()) return;
            var data = JSON.parse(localStorage.getItem(storageKey));
            if (data && Array.isArray(data.queue)) {
                state.queue = data.queue.filter(function (track) {
                    return track && Number.isInteger(Number(track.id)) && Number(track.id) > 0;
                }).map(function (track) {
                    return {
                        id: Number(track.id),
                        title: String(track.title || ''),
                        artist: String(track.artist || ''),
                        genre: String(track.genre || ''),
                        college: String(track.college || ''),
                        duration: Number(track.duration) > 0 ? Number(track.duration) : 0,
                        hasCover: track.hasCover === true,
                        liked: false,
                        likes: 0
                    };
                });
                state.index = Number.isInteger(data.index) && data.index >= 0 && data.index < state.queue.length ? data.index : 0;
                state.shuffle = data.shuffle === true;
                normalOrder = Array.isArray(data.normalOrder) ? data.normalOrder : [];
                resumeAt = Number.isFinite(data.seconds) && data.seconds > 0 ? data.seconds : 0;
                sourceName = typeof data.source === 'string' ? data.source : '';
                sourcePlaylistId = typeof data.playlistId === 'string' ? data.playlistId : null;
                if (Number.isFinite(data.volume)) setVolume(data.volume, true);
                if ((data.muted === true) !== muted) toggleMute(true);
                speed = data.speed >= 0.5 && data.speed <= 2 ? Number(data.speed) : 1;
                state.repeat = ['0', '1', '2'].indexOf(String(data.repeat)) >= 0 ? String(data.repeat) : '0';
            }
        } catch (e) { }
    }

    // ===== Sound effects =====
    var ctx = null, fx = null, fxFailed = false;
    var EQ_PRESETS = [
        { low: 0, mid: 0, high: 0, freq: 1000 },   // Flat
        { low: 7, mid: 0, high: -1, freq: 1000 },  // Bass boost
        { low: -3, mid: 4, high: 1, freq: 2500 },  // Vocal
        { low: 2, mid: 1, high: 3, freq: 3000 }    // Acoustic
    ];

    function buildGraph() {
        if (fx || fxFailed) return;
        var AC = window.AudioContext || window.webkitAudioContext;
        if (!AC) { fxFailed = true; return; }
        try {
            ctx = new AC();
            var input = ctx.createGain();
            var low = ctx.createBiquadFilter();
            low.type = 'lowshelf';
            low.frequency.value = 150;
            var mid = ctx.createBiquadFilter();
            mid.type = 'peaking';
            mid.Q.value = 0.9;
            var high = ctx.createBiquadFilter();
            high.type = 'highshelf';
            high.frequency.value = 6000;
            var mono = ctx.createGain();
            mono.channelCount = 1;
            mono.channelInterpretation = 'speakers';
            var comp = ctx.createDynamicsCompressor();
            var master = ctx.createGain();

            input.connect(low);
            low.connect(mid);
            mid.connect(high);
            high.connect(mono);
            mono.connect(comp);
            comp.connect(master);
            master.connect(ctx.destination);

            players.forEach(function (a) { ctx.createMediaElementSource(a).connect(input); });
            fx = { low: low, mid: mid, high: high, mono: mono, comp: comp, master: master };
        } catch (e) {
            fxFailed = true;
            fx = null;
        }
    }

    function applyFx() {
        var eq = Number(pref('eq')) || 0;
        var mono = pref('mono') === '1';
        var norm = pref('norm') === '1';

        if (!fx) {
            if (eq === 0 && !mono && !norm) return;
            buildGraph();
            if (!fx) return;
        }

        const band = key => Math.min(12, Math.max(-12, Number(pref(key)) || 0));
        var p = eq === 4 ? { low: band('eqLow'), mid: band('eqMid'), high: band('eqHigh'), freq: 1000 }
            : EQ_PRESETS[eq] || EQ_PRESETS[0];
        fx.low.gain.value = p.low;
        fx.mid.gain.value = p.mid;
        fx.mid.frequency.value = p.freq;
        fx.high.gain.value = p.high;
        fx.mono.channelCountMode = mono ? 'explicit' : 'max';

        if (norm) {
            fx.comp.threshold.value = -26;
            fx.comp.knee.value = 24;
            fx.comp.ratio.value = 6;
            fx.comp.attack.value = 0.005;
            fx.comp.release.value = 0.25;
            fx.master.gain.value = 1.35;
        } else {
            fx.comp.threshold.value = 0;
            fx.comp.ratio.value = 1;
            fx.master.gain.value = 1;
        }

        if (ctx && ctx.state === 'suspended') ctx.resume();
    }

    // ===== Which song comes next =====
    // Materialize the shuffle order so the queue, Previous, preloader and Next agree.
    function shuffled(items) {
        var copy = items.slice();
        for (var i = copy.length - 1; i > 0; i--) {
            var j = Math.floor(Math.random() * (i + 1));
            var swap = copy[i]; copy[i] = copy[j]; copy[j] = swap;
        }
        return copy;
    }

    function startShuffle() {
        var current = state.queue[state.index];
        normalOrder = state.queue.map(t => t.id);
        if (!current) return;
        state.queue = [current].concat(shuffled(state.queue.filter(t => t !== current)));
        state.index = 0;
    }

    function manualNext() {
        return state.queue.length ? (state.index + 1) % state.queue.length : -1;
    }

    function peekNext() {
        if (stopAfter || loopEnd !== null || !state.queue.length) return -1;
        if (state.repeat === '2') return state.index;
        if (state.index + 1 < state.queue.length) return state.index + 1;
        return state.repeat === '1' ? 0 : -1;
    }

    async function requestTracks(path, params) {
        var url = new URL(path, document.baseURI);
        params.forEach(pair => url.searchParams.append(pair[0], pair[1]));
        var response = await (window.itRead || fetch)(url, { credentials: 'same-origin', redirect: 'manual' });
        if (window.itCheckSessionExpired(response) || !response.ok) throw new Error('Tracks unavailable');
        return (await response.json()).data;
    }

    async function autoplayNext() {
        var path = playerRoot.getAttribute('data-next-url');
        if (!path || !state.queue.length || isPrivate()) return;
        var marker = sequence;
        var last = state.queue[state.index];
        try {
            var args = state.queue.slice(-60).map(t => ['exclude', t.id]);
            var options = await requestTracks(path, [['id', last.id]].concat(args));
            if (marker !== sequence || playing || pref('autoplay') !== '1' || isPrivate()
                    || peekNext() >= 0 || state.queue[state.index] !== last) return;
            var next = options.find(t => !state.queue.some(old => old.id === t.id));
            if (next) goTo(state.queue.push(next) - 1, true);
        } catch (_) { notice('Could not load more music.'); }
    }

    // Refresh likes and availability without storing account-specific likes in the queue.
    async function refreshTracks(tracks) {
        var path = playerRoot.getAttribute('data-metadata-url');
        if (!path || !tracks.length) return;
        try {
            for (var i = 0; i < tracks.length; i += 60) {
                var chunk = tracks.slice(i, i + 60);
                var result = await requestTracks(path, chunk.map(t => ['ids', t.id]));
                var byId = new Map(result.map(t => [t.id, t]));
                var missing = [];
                chunk.forEach(function (track) {
                    var info = byId.get(track.id);
                    if (!info) missing.push(track);
                    else if (state.queue.includes(track)) {
                        if (track.likeChanged) info.liked = track.liked;
                        Object.assign(track, info);
                    }
                });
                if (missing.length) removeTracks(missing.filter(t => state.queue.includes(t)).map(t => t.id), false);
            }
            render();
            saveState();
        } catch (_) { /* A network outage must not erase the saved queue. */ }
    }

    // ===== Loading, crossfade and gapless =====
    function setSrc(a, id) {
        if (a._id === id && a.getAttribute('src')) return;
        a._backing = null;
        a._id = id;
        a.src = audioUrl + id + (pref('saver') === '1' ? '?saver=true' : '');
    }

    function switchBacking(id) {
        const track = state.queue[state.index];
        if (!track || (id && (!Number.isInteger(id) || id <= 0))) return;
        const position = checkpoint(), resume = playing || !audio.paused;
        cancelFade();
        sequence++;
        lastCurrentTime = null;
        audio._id = track.id;
        setFlow(resume ? 'loading' : 'paused');
        audio._backing = id;
        audio.src = audioUrl + (id || track.id);
        resumeAt = position;
        audio.playbackRate = speed;
        if (resume) tryPlay();
        else audio.load();
        render();
    }

    function leadSeconds() {
        if (followingRoom) return 0;
        var x = Number(pref('xfade')) || 0;
        if (x > 0) return x;
        return pref('gapless') === '1' ? 0.06 : 0;
    }

    function preloadNext() {
        if (crossing || leadSeconds() <= 0) return;
        var nx = peekNext();
        if (nx < 0) return;
        spare.preload = 'auto';
        setSrc(spare, state.queue[nx].id);
    }

    function cancelFadeTimers() {
        if (fadeTimer) { clearInterval(fadeTimer); fadeTimer = null; }
        if (fadeGuard) { clearTimeout(fadeGuard); fadeGuard = null; }
    }

    function unload(a) {
        a.pause();
        a.removeAttribute('src');
        a._id = null;
        try { a.load(); } catch (e) { }
    }

    function cancelFade() {
        cancelFadeTimers();
        if (crossing) {
            crossing = false;
            unload(spare);
        }
        audio.volume = userVolume;
    }

    function finishCross(out, inc) {
        if (!crossing) return;
        cancelFadeTimers();
        crossing = false;
        unload(out);
        inc.volume = userVolume;
        preloadNext();
    }

    function crossTo(idx, fadeSec) {
        if (crossing) return;
        var out = audio, inc = spare;
        resetTransition();

        if (!state.queue[idx]) return;
        state.index = idx;
        failed = false;
        resetPlaybackTracking();

        setSrc(inc, state.queue[idx].id);
        inc.volume = fadeSec > 0 ? 0 : userVolume;

        audio = inc;
        spare = out;
        crossing = true;
        tryPlay();

        var dur = fadeSec > 0 ? fadeSec : 0.4;
        var t0 = Date.now();
        fadeTimer = setInterval(function () {
            var k = Math.min(1, (Date.now() - t0) / (dur * 1000));
            if (fadeSec > 0) {
                out.volume = userVolume * Math.cos(k * Math.PI / 2);
                inc.volume = userVolume * Math.sin(k * Math.PI / 2);
            }
            if (k >= 1) finishCross(out, inc);
        }, 40);
        fadeGuard = setTimeout(function () { finishCross(out, inc); }, dur * 1000 + 2000);

        updateProgress();
        render();
        saveState();
    }

    function tick() {
        if (crossing || !playing || !hasDuration()) return;
        if (loopEnd !== null && !audio.seeking && audio.currentTime >= loopEnd) { audio.currentTime = loopStart; return; }
        var lead = Math.min(leadSeconds(), audio.duration / 2);
        if (lead <= 0) return;
        if (audio.duration - audio.currentTime > lead + 0.05) return;
        // One full song per Express leg. Crossfade and gapless normally promote
        // the next song early. Here only the active audio's ended event may do so.
        if ($('iskoExpress')) return;
        var nx = peekNext();
        if (nx < 0 || spare.readyState < 2 || spare._id !== state.queue[nx].id) return;
        crossTo(nx, (Number(pref('xfade')) || 0) > 0 ? lead : 0);
    }
    setInterval(tick, 50);

    // ===== Basic controls =====
    function notice(message, retry, persistent) {
        clearTimeout(noticeTimer);
        var host = $('itPlaybackNotice');
        if (!host) return;
        setText('itFullStatus', message || '');
        if ($('hfRetry')) $('hfRetry').hidden = !retry;
        host.hidden = !message;
        setText('itPlaybackMessage', message || '');
        var button = host.querySelector('[data-action="retry"]');
        if (button) button.hidden = !retry;
        if (!persistent && message) noticeTimer = setTimeout(() => {
            if (flow === 'waiting') notice('Buffering…', false, true);
            else notice('');
        }, 4500);
    }

    function resetTransition() {
        draggedRange = seekPreviewTime = null;
        seeking = false;
        setFlow('paused');
        sequence++;
        resumeAt = 0;
        loopStart = loopEnd = null;
        setText('itLoop', 'Set loop start');
        attempts = 0;
        waitingOnline = false;
        clearTimeout(retryTimer);
        notice('');
    }

    function retry() {
        var seconds = checkpoint();
        cancelFade();
        unload(audio);
        goTo(state.index, true, seconds, true);
    }

    function handleFailure() {
        if (audio._backing) {
            switchBacking(null);
            notice('Instrumental unavailable. Back to the original recording.');
            return;
        }
        if (audio.getAttribute('src')?.endsWith('?saver=true') && audio.error && audio.error.code >= 3) {
            switchBacking(null);
            notice('Data saver unavailable. Playing the original recording.');
            return;
        }
        if (failed || !audio.getAttribute('src')) return;
        cancelFade();
        playing = false;
        failed = true;
        setFlow('error');
        render();
        if (window.navigator && window.navigator.onLine === false) {
            waitingOnline = true;
            notice('Offline. Playback will retry when you reconnect.', true, true);
            return;
        }
        if (window.itDatabaseUnavailable) {
            var marker = sequence, target = audio, position = checkpoint();
            window.itDatabaseUnavailable().then(function (unavailableNow) {
                if (marker !== sequence || target !== audio || !failed) return;
                if (!unavailableNow) { handleTrackFailure(); return; }
                resumeAt = position;
                if (attempts >= 6) {
                    notice('Still reconnecting. Press Play to retry this track.', true, true);
                    return;
                }
                attempts++;
                notice('Reconnecting… Keeping your place in this track.', true, true);
                retryTimer = setTimeout(function () {
                    if (marker === sequence && failed && target === audio) retry();
                }, 10000);
            });
            return;
        }
        handleTrackFailure();
    }

    function handleTrackFailure() {
        if ((!audio.error || audio.error.code === 2) && attempts < 2) {
            notice('Connection interrupted. Retrying…', false, true);
            retryTimer = setTimeout(retry, ++attempts * 1200);
            return;
        }
        var current = state.queue[state.index];
        if (!current) return;
        unavailable.add(current.id);
        var next = state.queue.findIndex((t, i) => i > state.index && !unavailable.has(t.id));
        if (next < 0 && state.repeat === '1') next = state.queue.findIndex(t => !unavailable.has(t.id));
        if (next >= 0 && !stopAfter) {
            goTo(next, true);
            notice('Skipped “' + current.title + '”. Audio unavailable or unsupported.');
        } else notice('Audio unavailable. Check your connection or try another track.', true, true);
    }

    window.addEventListener('online', function () { if (waitingOnline) retry(); });

    function tryPlay() {
        applyFx();
        var target = audio, marker = sequence;
        target.playbackRate = speed;
        var p = target.play();
        if (p && p.catch) {
            p.catch(function (err) {
                if (marker !== sequence || target !== audio || (err && err.name === 'AbortError')) return;
                if (err && err.name === 'NotAllowedError') {
                    playing = false;
                    setFlow('paused');
                    notice('Press Play to resume playback.', false, true);
                    render();
                } else handleFailure();
            });
        }
    }

    function goTo(i, autoplay, position, retrying) {
        if (!state.queue[i]) return;
        cancelFade();
        var count = attempts;
        resetTransition();
        if (retrying) attempts = count;
        state.index = i;
        failed = false;
        resetPlaybackTracking();
        var id = state.queue[i].id;
        var same = audio._id === id && !!audio.getAttribute('src');
        if (!autoplay) audio.pause();
        setSrc(audio, id);
        resumeAt = Number.isFinite(position) && position > 0 ? position : 0;
        // An already-loaded source will not emit another loadedmetadata event.
        if (same && hasDuration()) {
            audio.currentTime = resumeAt < audio.duration - 0.5 ? resumeAt : 0;
            resumeAt = 0;
        }
        audio.volume = userVolume;
        updateProgress();
        if (autoplay) tryPlay();
        render();
        saveState();
    }

    function advance() {
        if (followingRoom) { pause(); return; }
        unavailable.clear();
        if (loopEnd !== null) { audio.currentTime = loopStart; tryPlay(); return; }
        var nx = peekNext();
        if (nx >= 0) {
            // Keep preloading useful without overlapping songs on the Express page.
            // Recheck the next ID in case the listener edited or shuffled the queue.
            if ($('iskoExpress') && leadSeconds() > 0 && spare._id === state.queue[nx].id &&
                spare.paused && spare.readyState >= 2 && !spare.error && !spare._backing) {
                var finished = audio;
                audio = spare;
                spare = finished;
                unload(spare);
            }
            goTo(nx, true);
            return;
        }
        playing = false;
        var allowNext = !stopAfter && pref('autoplay') === '1';
        if (stopAfter && $('itSleep')) $('itSleep').value = '0';
        stopAfter = false;
        render();
        saveState();
        if (allowNext) autoplayNext();
    }

    function pause(yieldToAnotherTab) {
        if (yieldToAnotherTab) yielded = true;
        sequence++;
        clearTimeout(retryTimer);
        waitingOnline = false;
        cancelFade();
        audio.pause();
    }

    function toggle() {
        if (!state.queue.length) return;
        if (failed) { attempts = 0; retry(); return; }
        if (!audio.getAttribute('src')) { goTo(state.index, true, resumeAt); return; }
        if (audio.paused) tryPlay(); else pause();
    }

    function trackFromElement(id, element, existing) {
        var track = existing || { id: id, title: '', artist: '', college: '', duration: 0, genre: '', hasCover: false, liked: false, likes: 0 };
        if (!element) return track;
        ['title', 'artist', 'college', 'genre'].forEach(function (key) {
            var value = element.getAttribute('data-' + key);
            if (value !== null) track[key] = value;
        });
        var duration = element.getAttribute('data-duration');
        if (duration !== null) track.duration = Number(duration) > 0 ? Number(duration) : 0;
        var cover = element.getAttribute('data-has-cover');
        if (cover !== null) track.hasCover = cover === 'true';
        var liked = element.getAttribute('data-liked');
        if (liked !== null) track.liked = liked === '1';
        var likes = element.getAttribute('data-likes');
        if (likes !== null) track.likes = parseInt(likes, 10) || 0;
        if (liked === null) {
            var heart = document.querySelector('.tt-like[data-track-id="' + id + '"]');
            if (heart) track.liked = heart.getAttribute('aria-pressed') === 'true';
        }
        return track;
    }

    function playById(id, source) {
        if (!Number.isInteger(id) || id <= 0) return;
        var i = state.queue.findIndex(function (track) { return track.id === id; });
        if (i >= 0) trackFromElement(id, source, state.queue[i]);
        else if (source) i = state.queue.push(trackFromElement(id, source)) - 1;
        if (i < 0) return;
        sourceName = '';
        sourcePlaylistId = null;
        if (i === state.index && audio.getAttribute('src')) toggle(); else goTo(i, true);
    }

    function trackForContext(id) {
        var track = state.queue.find(function (item) { return item.id === id; });
        var elements = document.querySelectorAll('[data-play]');
        for (var i = 0; i < elements.length; i++) {
            if (parseInt(elements[i].getAttribute('data-play'), 10) === id) return trackFromElement(id, elements[i], track);
        }
        return track || null;
    }

    function playContext(id, contextIds) {
        id = parseInt(id, 10);
        if (!Number.isInteger(id) || id <= 0) return;
        var ids = Array.isArray(contextIds) ? contextIds.slice() : [];
        if (ids.indexOf(id) < 0) ids.push(id);
        var seen = new Set();
        var queue = ids.map(function (value) { return parseInt(value, 10); })
            .filter(function (value) { return Number.isInteger(value) && value > 0 && !seen.has(value) && seen.add(value); })
            .map(trackForContext).filter(Boolean);
        var index = queue.findIndex(function (track) { return track.id === id; });
        if (index < 0) { window.itPlayTrack(id); return; }
        playList(queue, index, '');
    }

    function playList(queue, index, name, shuffle, playlistId) {
        if (!queue.length) return;
        sourceName = name || '';
        sourcePlaylistId = playlistId || null;
        if (shuffle) state.shuffle = true;
        resetQueueTools();
        state.queue = queue;
        state.index = index;
        normalOrder = [];
        if (state.shuffle) startShuffle();
        goTo(state.index, true);
    }

    // Expose global itPlayTrack for dedications and other features
    window.itPlayTrack = function (id, title, artist, source) {
        id = parseInt(id, 10);
        if (!Number.isInteger(id) || id <= 0) return;

        var i = state.queue.findIndex(function (track) { return track.id === id; });
        var track = trackFromElement(id, source, state.queue[i]);
        if (title) track.title = title;
        if (artist) track.artist = artist;
        if (i < 0) i = state.queue.push(track) - 1;
        goTo(i, true);
    };

    function prev() {
        if (!state.queue.length) return;
        if (audio.getAttribute('src') && audio.currentTime > 3) { audio.currentTime = 0; return; }
        goTo((state.index - 1 + state.queue.length) % state.queue.length, true);
    }

    function seekBy(sec) {
        if (!hasDuration()) return;
        audio.currentTime = Math.max(0, Math.min(audio.duration, audio.currentTime + sec));
    }

    function setVolume(v, restoring) {
        userVolume = Math.max(0, Math.min(1, v));
        if (!crossing) { audio.volume = userVolume; spare.volume = userVolume; }
        if (!restoring) { saveState(); updateSound(); }
    }

    function toggleMute(restoring) {
        muted = !muted;
        players.forEach(function (a) { a.muted = muted; });
        if (!restoring) { saveState(); updateSound(); }
    }

    function updateSound() {
        if ($('itFullVolume')) $('itFullVolume').value = String(userVolume);
        if ($('itVolume')) $('itVolume').value = String(userVolume);
        setText('itMute', muted ? 'Unmute' : 'Mute');
        window.dispatchEvent(new CustomEvent('player:sound', { detail: { muted, volume: userVolume } }));
        setText('itLevel', muted ? 'Muted' : Math.round(userVolume * 100) + '%');
    }

    function toggleShuffle() {
        state.shuffle = !state.shuffle;
        if (state.shuffle) startShuffle();
        else {
            var current = state.queue[state.index];
            var ranks = new Map(normalOrder.map((id, i) => [id, i]));
            state.queue.sort((a, b) => (ranks.get(a.id) ?? Infinity) - (ranks.get(b.id) ?? Infinity));
            state.index = Math.max(0, state.queue.indexOf(current));
            normalOrder = [];
        }
        preloadNext();
        render();
        saveState();
    }

    function toggleRepeat() {
        state.repeat = state.repeat === '0' ? '1' : state.repeat === '1' ? '2' : '0';
        render();
        saveState();
    }

    // ===== Favorite =====
    function toggleFavorite() {
        var t = state.queue[state.index];
        if (!t) return;

        var url = new URL(likeUrl, document.baseURI);
        url.searchParams.set('id', t.id);
        window.itToggleFavorite(t.id, url);
    }

    function postForm(url, id) {
        var body = new URLSearchParams();
        body.set('__RequestVerificationToken', getAntiforgeryToken());
        body.set('id', id);
        return fetch(url, {
            method: 'POST',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
            body: body.toString(),
            credentials: 'same-origin',
            redirect: 'manual'
        });
    }

    function getAntiforgeryToken() {
        var input = document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    }

    // ===== Things that happen when a song starts =====
    function resetPlaybackTracking() {
        playbackStarted = false;
        recordedFor = null;
        listenedSeconds = 0;
        lastCurrentTime = null;
    }

    function trackPlaybackTime() {
        if (audio.seeking || flow === 'seeking') {
            lastCurrentTime = null;
            updateProgress();
            return;
        }
        // A delayed waiting event can leave the scene stopped after audio resumes.
        // Require actual forward playback with buffered data. A seek is not a resume.
        if (flow === 'waiting' && playing && !failed && !seeking && !audio.paused &&
            !audio.ended && audio.readyState >= 3 && audio.currentTime > waitingAt) {
            lastCurrentTime = null;
            setFlow('playing');
        }
        if (lastCurrentTime !== null && !audio.paused && flow === 'playing') {
            var delta = audio.currentTime - lastCurrentTime;
            if (delta > 0 && delta < 2) listenedSeconds += delta;
            if (listenedSeconds >= 5) { attempts = 0; unavailable.clear(); }
            if (listenedSeconds >= 30) recordPlay();
        }
        lastCurrentTime = audio.currentTime;
        if (Date.now() - lastSave > 5000) { lastSave = Date.now(); saveState(); }
        updateProgress();
    }

    function announce(t) {
        if (pref('announce') === '1' && typeof window.itAnnounceStatus === 'function') {
            window.itAnnounceStatus('Now playing: ' + t.title + ' by ' + t.artist);
        }
    }

    function recordPlay() {
        var t = state.queue[state.index];
        if (!t || recordedFor === t.id || isPrivate()) return;
        recordedFor = t.id;
        postForm(playUrl, t.id)
            .then(function (r) {
                if (window.itCheckSessionExpired(r)) return;
                if (!r.ok) throw new Error('play request failed');
            })
            .catch(function () { window.itAnnounceStatus('Could not record this play. Please try again.'); });
    }

    // ===== Display =====
    function playbackPosition() {
        var track = state.queue[state.index];
        var duration = hasDuration() ? audio.duration : 0;
        var seconds = duration > 0 ? Math.max(0, Math.min(duration, audio.currentTime || 0)) : 0;
        // Use the same visible leg for media events and animation frames. Keep the
        // real audio position intact for lyrics, listening history and media controls.
        var displayed = seeking && seekPreviewTime !== null ? seekPreviewTime : seconds;
        var legProgress = duration > 0 ? Math.min(1, Math.max(0, displayed / duration)) : 0;
        return {
            duration: duration,
            playbackRate: speed,
            trackId: track && audio._id === track.id && audio.getAttribute('src') ? track.id : null,
            seconds: seconds,
            journeyProgress: route ? Math.min(1, (route.departure + legProgress) / route.legs) : null
        };
    }

    function updateProgress() {
        var position = playbackPosition();
        var duration = position.duration;
        var currentTime = seeking && seekPreviewTime !== null ? seekPreviewTime : position.seconds;
        var percentage = duration > 0 ? (currentTime / duration) * 100 : 0;
        var seek = document.getElementById('itSeek');
        if (seek) {
            seek.disabled = duration <= 0;
            if (!seeking) seek.value = String(percentage);
            seek.style.setProperty('--p', percentage + '%');
            seek.setAttribute('aria-valuetext', fmt(currentTime) + ' of ' + fmt(Math.ceil(duration)));
        }
        var expandedSeek = $('itFullSeek');
        if (expandedSeek) {
            expandedSeek.disabled = duration <= 0;
            if (draggedRange !== expandedSeek) expandedSeek.value = String(percentage);
            expandedSeek.style.setProperty('--p', percentage + '%');
            expandedSeek.setAttribute('aria-valuetext', fmt(currentTime) + ' of ' + fmt(Math.ceil(duration)));
            setText('itFullTime', fmt(currentTime));
            setText('itRemaining', duration ? '−' + fmt(Math.max(0, duration - currentTime)) : '—');
        }
        setText('itTime', fmt(currentTime));
        setText('acRouteClock', fmt(currentTime) + ' / ' + fmt(Math.ceil(duration)));
        // Keep paused seeks, off-screen views and reduced motion accurate even
        // when the Express animation loop is not running.
        if (route && route.host === $('itStops')) {
            route.fill.style.width = (100 * position.journeyProgress) + '%';
        }
        setText('itDur', duration ? fmt(Math.ceil(duration)) : '—');
        if ($('itPlayerPanel')?.inert === false && !$('itPanelQueue')?.hidden) updateQueueTime();
        window.dispatchEvent(new CustomEvent('player:progress', { detail: position }));
        if (seeking && draggedRange) {
            window.dispatchEvent(new CustomEvent('player:scrub', { detail: percentage / 100 }));
        }
    }

    function seekToValue(value) {
        if (!hasDuration()) return;
        var percentage = Number(value);
        if (!Number.isFinite(percentage)) return;
        seekPreviewTime = audio.duration * Math.max(0, Math.min(100, percentage)) / 100;
        seeking = true;
        lastCurrentTime = null;
        try { audio.currentTime = seekPreviewTime; } catch (error) { seeking = false; seekPreviewTime = null; return; }
        updateProgress();
    }

    function finishSeeking() {
        seeking = false;
        seekPreviewTime = null;
        updateProgress();
    }

    function renderNextStop() {
        if (!$('auNextStop')) return;
        var t = state.queue[state.index];
        var nextStop = peekNext();
        setText('auNextStop', !t ? '' : loopEnd !== null ? 'Looping selection'
            : nextStop < 0 ? 'End of ride' : (state.repeat === '2' ? 'Replay · ' : '') + state.queue[nextStop].title);
    }

    function routeStatus() {
        if (!state.queue.length) return '';
        if (failed || flow === 'error') return 'UNAVAILABLE';
        if (flow === 'waiting') return 'BUFFERING…';
        if (flow === 'loading') return 'LOADING…';
        if (flow === 'seeking') return 'SEEKING…';
        return flow === 'playing' ? 'NOW PLAYING' : 'PAUSED';
    }

    function render() {
        var t = state.queue[state.index];
        var status = $('acRouteStatus') ? routeStatus() : failed ? 'UNAVAILABLE' : (playing ? 'NOW PLAYING' : 'PAUSED');
        var empty = $('acRouteEmpty');
        if (empty) {
            empty.hidden = !!t;
            $('iskoExpress')?.classList.toggle('is-empty', !t);
            var restore = $('acRouteUndo');
            if (restore) {
                restore.hidden = !undoQueue;
                restore.onclick = function () {
                    undo();
                    document.querySelector('#iskoExpress [data-action="toggle"]')?.focus();
                };
            }
        }
        setText('acRouteStatus', status);
        renderNextStop();
        setText('itTicker', ($('acRouteStatus') ? '' : status + ' ► ') + (t ? t.title : ''));
        setText('acRouteNumber', t ? 'Stop ' + (state.index + 1) + ' of ' + state.queue.length : '');
        setText('itDockTitle', t ? t.title : '');
        setText('itDockArtist', t ? t.artist : '');
        var dockText = document.querySelector('.it-dock-text[data-expand-player]');
        if (dockText) {
            dockText.title = t ? t.title + ' — ' + t.artist : '';
            dockText.setAttribute('aria-label', t ? 'Expand Now Playing: ' + dockText.title : 'Expand Now Playing');
        }

        var duration = t && audio._id === t.id && hasDuration() ? audio.duration : t && t.duration;
        setText('itTickerSub', t ? [t.artist, t.college, duration > 0 ? fmt(Math.ceil(duration)) : ''].filter(Boolean).join(' · ') : '');

        var label = playing ? 'Pause' : 'Play';
        Array.prototype.forEach.call(document.querySelectorAll('[data-action="toggle"]'), function (b) {
            b.setAttribute('aria-label', label);
        });
        Array.prototype.forEach.call(document.querySelectorAll('[data-label="toggle"]'), function (el) {
            el.textContent = label;
        });
        Array.prototype.forEach.call(document.querySelectorAll('[data-action="like"]'), function (b) {
            if (t) {
                b.classList.toggle('on', t.liked);
                b.setAttribute('aria-pressed', t.liked ? 'true' : 'false');
                b.setAttribute('aria-label', t.liked ? 'Remove from favorites' : 'Add to favorites');
            }
        });
        Array.prototype.forEach.call(document.querySelectorAll('[data-action="shuffle"]'), function (b) {
            b.classList.toggle('on', state.shuffle);
            b.setAttribute('aria-pressed', state.shuffle ? 'true' : 'false');
        });

        document.body.classList.toggle('it-is-playing', playing);
        document.body.classList.toggle('it-has-player', state.queue.length > 0);
        renderStops();
        paintBuffer();
        renderQueue();
        updateNowPlaying();
        updateProgress();
        Array.prototype.forEach.call(document.querySelectorAll('[data-action="repeat"]'), function (button) {
            var mode = state.repeat === '1' ? 'all' : state.repeat === '2' ? 'one' : 'off';
            var active = state.repeat !== '0';
            button.classList.toggle('on', active);
            button.setAttribute('data-repeat-mode', mode);
            button.setAttribute('aria-label', 'Repeat ' + mode);
            button.setAttribute('aria-pressed', String(active));
            button.title = 'Repeat ' + mode;
            if (button.getAttribute('data-ac-repeat') == null) button.textContent = state.repeat === '2' ? '↻¹' : '↻';
        });
        var volumeControl = document.getElementById('itVolume');
        if (volumeControl) volumeControl.value = String(userVolume);
        updateSound();

        // Update current row in lists
        {
            Array.prototype.forEach.call(document.querySelectorAll('[data-play]'), function (el) {
                el.classList.toggle('is-current', !!t && parseInt(el.getAttribute('data-play'), 10) === t.id);
            });
        }
        window.dispatchEvent(new CustomEvent('player:changed', { detail: { track: t || null, index: state.index, playing: playing } }));
    }

    var route;
    function renderStops() {
        route = null;
        var host = document.getElementById('itStops');
        if (!host) return;
        var n = Math.min(5, state.queue.length);
        var firstQueueIndex = Math.max(0, Math.min(state.index - 2, state.queue.length - n));
        if (n === 0) { host.textContent = ''; return; }

        var focused = document.activeElement;
        var focusedIndex = focused && host.contains(focused) ? focused.getAttribute('data-queue-index') : null;
        var focusedStop;
        var currentStop;
        host.textContent = '';
        var inner = make('div', 'it-stops-inner');
        // Reserve a final destination so the last track, even a solo track, has a full leg.
        var terminal = firstQueueIndex + n === state.queue.length;
        var columns = n + (terminal ? 1 : 0);
        inner.style.setProperty('--n', columns);
        var line = make('div', 'it-stops-line');
        var fill = make('div', 'it-stops-fill');
        var jeep = make('span', 'it-jeep');
        jeep.setAttribute('aria-hidden', 'true');
        fill.appendChild(jeep);
        line.appendChild(fill);
        inner.appendChild(line);
        route = { host: host, fill: fill, departure: state.index - firstQueueIndex, legs: columns - 1 };
        var row = make('div', 'it-stops-row');
        for (var offset = 0; offset < n; offset++) {
            (function (queueIndex) {
                var track = state.queue[queueIndex];
                var isCurrent = queueIndex === state.index;
                var b = make('button', 'it-stop' + (isCurrent ? ' here' : '') + (queueIndex <= state.index ? ' done' : ''));
                b.type = 'button';
                b.setAttribute('data-queue-index', String(queueIndex));
                b.setAttribute('aria-current', isCurrent ? 'true' : 'false');
                b.setAttribute('aria-label', 'Play ' + track.title + ', Stop ' + (queueIndex + 1));
                if (isCurrent) currentStop = b;
                if (focusedIndex === String(queueIndex)) focusedStop = b;

                b.setAttribute('title', track.title);
                b.appendChild(make('span', 'it-stop-dot'));

                var name = make('span', 'it-stop-name');
                name.textContent = track.title;
                b.appendChild(name);

                var k = make('span', 'it-stop-k');
                k.textContent = 'Stop ' + (queueIndex + 1);
                b.appendChild(k);

                b.addEventListener('click', function () {
                    var selectedIndex = Number(b.getAttribute('data-queue-index'));
                    if (Number.isInteger(selectedIndex) && state.queue[selectedIndex]) goTo(selectedIndex, true);
                });
                row.appendChild(b);
            })(firstQueueIndex + offset);
        }
        if (terminal) {
            var end = make('span', 'it-stop ac-terminal');
            end.appendChild(make('span', 'it-stop-dot'));
            var label = make('span', 'it-stop-name');
            label.textContent = state.repeat === '1' ? 'Return' : state.repeat === '2' ? 'Replay' : 'Destination';
            end.appendChild(label);
            var flag = make('span', 'it-stop-k');
            flag.textContent = state.repeat === '0' ? 'End' : 'Loop';
            end.appendChild(flag);
            row.appendChild(end);
        }
        inner.appendChild(row);
        host.appendChild(inner);
        if (focusedIndex !== null) (focusedStop || currentStop).focus({ preventScroll: true });
    }

    var undoQueue = null;
    var queueSelection = new Set();
    var expandedRow = null;

    function resetQueueTools() {
        undoQueue = null;
        queueSelection.clear();
        expandedRow = null;
        if ($('itQueueFilter')) $('itQueueFilter').value = '';
        if ($('itQueueManage')) $('itQueueManage').open = false;
    }

    function rememberQueue() {
        undoQueue = { queue: state.queue.slice(), index: state.index, seconds: checkpoint(),
            name: sourceName, playlistId: sourcePlaylistId, normal: normalOrder.slice(), shuffle: state.shuffle };
        var button = document.querySelector('[data-queue-op="undo"]');
        if (button) button.disabled = false;
    }

    function undo() {
        if (!undoQueue) return;
        var previous = undoQueue, current = state.queue[state.index];
        undoQueue = null;
        state.queue = previous.queue;
        sourceName = previous.name;
        sourcePlaylistId = previous.playlistId;
        state.shuffle = previous.shuffle;
        normalOrder = previous.normal;
        var index = state.queue.indexOf(current);
        if (index < 0) goTo(previous.index, false, previous.seconds);
        else { state.index = index; preloadNext(); render(); saveState(); }
        var button = document.querySelector('[data-queue-op="undo"]');
        if (button) button.disabled = true;
    }

    function moveTrack(id, target) {
        var from = state.queue.findIndex(t => t.id === id);
        if (from < 0 || from === target || target < 0 || target >= state.queue.length) return;
        rememberQueue();
        var current = state.queue[state.index];
        state.queue.splice(target, 0, state.queue.splice(from, 1)[0]);
        state.index = state.queue.indexOf(current);
        preloadNext();
        render();
        saveState();
        window.itAnnounceStatus('Moved to position ' + (target + 1));
    }

    function appendTracks(tracks, next) {
        var current = state.queue[state.index];
        var seen = new Set(next ? (current ? [current.id] : []) : state.queue.map(t => t.id));
        var extra = tracks.filter(t => t && Number.isInteger(t.id) && t.id > 0 && !seen.has(t.id) && seen.add(t.id));
        if (!extra.length) { notice('Already in the queue.'); return; }
        rememberQueue();
        if (next && current) {
            state.queue = state.queue.filter(t => t === current || !seen.has(t.id));
            state.index = state.queue.indexOf(current);
            state.queue = state.queue.slice(0, state.index + 1).concat(extra, state.queue.slice(state.index + 1));
        } else state.queue = state.queue.concat(extra);
        preloadNext();
        render();
        saveState();
        notice(next ? 'Playing next.' : 'Added to queue.');
    }

    function removeTracks(ids, remember = true) {
        if (!ids.length) return;
        if (remember) rememberQueue();
        var removed = new Set(ids), current = state.queue[state.index];
        var resume = playing;
        var nextIndex = state.queue.slice(0, state.index).filter(t => !removed.has(t.id)).length;
        state.queue = state.queue.filter(t => !removed.has(t.id));
        normalOrder = normalOrder.filter(id => !removed.has(id));
        if (!state.queue.length) {
            resetTransition();
            cancelFade();
            unload(audio);
            unload(spare);
            state.index = 0;
            sourceName = '';
            sourcePlaylistId = null;
            playing = false;
            failed = false;
            setFlow('paused');
            resetPlaybackTracking();
        } else if (current && removed.has(current.id)) {
            goTo(Math.min(nextIndex, state.queue.length - 1), resume && nextIndex < state.queue.length);
        } else {
            state.index = nextIndex;
            preloadNext();
        }
        render();
        saveState();
    }

    function addToQueue(track) {
        if (!track || !Number.isInteger(track.id) || track.id <= 0) return;
        if (state.queue.some(function (item) { return item.id === track.id; })) {
            window.itAnnounceStatus(track.title + ' is already in the queue.');
            return;
        }

        state.queue.push({
            id: track.id,
            title: track.title || '',
            artist: track.artist || '',
            college: track.college || '',
            duration: Number(track.duration) > 0 ? Number(track.duration) : 0,
            genre: track.genre || '',
            hasCover: track.hasCover === true,
            liked: track.liked === true,
            likes: Number.isInteger(track.likes) ? track.likes : 0
        });
        if (state.queue.length === 1) state.index = 0;
        render();
        saveState();
        window.itAnnounceStatus('Added ' + (track.title || 'track') + ' to the queue.');
    }

    function renderAvailableTracks(host) {
        var candidates = document.querySelectorAll('[data-play]');
        var seen = new Set(state.queue.map(function (track) { return track.id; }));
        var available = [];
        for (var i = 0; i < candidates.length && available.length < 60; i++) {
            var id = parseInt(candidates[i].getAttribute('data-play'), 10);
            if (!Number.isInteger(id) || id <= 0 || seen.has(id)) continue;
            var track = trackForContext(id);
            if (!track) continue;
            seen.add(id);
            available.push(track);
        }
        if (!available.length) return;

        var section = make('section', 'it-queue-add');
        var heading = make('h3');
        heading.textContent = 'Add tracks from this page';
        section.appendChild(heading);
        var list = make('ul', 'it-queue-add-list');
        available.forEach(function (track) {
            var item = make('li', 'it-queue-add-item');
            var info = make('span', 'it-queue-add-info');
            var title = make('span', 'it-queue-title');
            title.textContent = track.title;
            var artist = make('span', 'it-queue-artist');
            artist.textContent = track.artist;
            info.appendChild(title);
            info.appendChild(artist);
            var button = make('button', 'it-queue-add-button');
            button.type = 'button';
            button.textContent = 'Add';
            button.setAttribute('aria-label', 'Add ' + track.title + ' to queue');
            button.setAttribute('data-queue-track', track.id);
            button.addEventListener('click', function () { addToQueue(track); });
            item.appendChild(info);
            item.appendChild(button);
            list.appendChild(item);
        });
        section.appendChild(list);
        host.appendChild(section);
    }

    // Keep selection independent of the filter and of deferred rendering for long queues.
    function renderQueue() {
        var host = document.getElementById('itQueue');
        if (!host) return;

        if (queueSelection.size || expandedRow !== null) {
            var ids = new Set(state.queue.map(track => track.id));
            queueSelection.forEach(id => { if (!ids.has(id)) queueSelection.delete(id); });
            if (!ids.has(expandedRow)) expandedRow = null;
        }

        // Avoid creating thousands of buttons on every transport action in a closed panel.
        if (state.queue.length > 100 && ($('itPanelQueue')?.hidden || $('itPlayerPanel')?.inert)) { host.textContent = ''; return; }
        var focused = document.activeElement;
        var focusedId = host.contains(focused) && (focused.getAttribute('data-queue-track') || focused.getAttribute('data-row-id'));
        var focusedAction = focusedId && focused.dataset.queueControl;
        host.textContent = '';
        if (state.queue.length) {
            var list = make('ol');
            list.className = 'it-queue-list';
            state.queue.forEach(function (track, i) {
                var li = make('li', 'it-queue-item');
                if (i === state.index) li.classList.add('is-current');
                if (i < state.index) li.classList.add('is-played');
                var button = make('button', 'it-queue-button');
                button.type = 'button';
                button.setAttribute('aria-label', 'Play ' + track.title + ' by ' + track.artist);
                button.setAttribute('data-queue-track', track.id);
                if (i === state.index) button.setAttribute('aria-current', 'true');

                var art = make('div', 'it-queue-art it-art it-art-sm');
                art.dataset.sleeve = String(track.id % 5);
                if (track.hasCover) {
                    var img = make('img');
                    img.addEventListener('error', () => img.remove(), { once: true });
                    img.src = coverUrl + track.id;
                    img.alt = '';
                    img.loading = 'lazy';
                    art.appendChild(img);
                }

                var info = make('div', 'it-queue-info');
                var title = make('div', 'it-queue-title');
                title.textContent = track.title;
                info.appendChild(title);
                var artist = make('div', 'it-queue-artist');
                artist.textContent = track.artist;
                info.appendChild(artist);

                button.appendChild(art);
                button.appendChild(info);
                button.addEventListener('click', function () { goTo(i, true); });
                li.dataset.queueId = String(track.id);
                li.dataset.search = (track.title + ' ' + track.artist).toLowerCase();
                li.draggable = true;
                li.addEventListener('dragstart', e => e.dataTransfer.setData('text/plain', String(track.id)));
                li.addEventListener('dragover', e => e.preventDefault());
                li.addEventListener('drop', e => { e.preventDefault(); moveTrack(Number(e.dataTransfer.getData('text/plain')), i); });
                li.appendChild(button);
                var label = make('small', 'ac-queue-position');
                label.textContent = (i === state.index ? 'Current' : i < state.index ? 'Played' : 'Up next') +
                    (track.duration ? ' · ' + fmt(Math.ceil(track.duration)) : '');
                info.appendChild(label);

                var checkTarget = make('label', 'ac-queue-check');
                var check = make('input');
                check.type = 'checkbox';
                check.value = String(track.id);
                check.checked = queueSelection.has(track.id);
                check.setAttribute('data-row-id', track.id);
                check.dataset.queueControl = 'check';
                check.setAttribute('aria-label', 'Select ' + track.title);
                check.addEventListener('change', function () {
                    if (check.checked) queueSelection.add(track.id);
                    else queueSelection.delete(track.id);
                    filterQueue();
                });
                checkTarget.appendChild(check);
                li.appendChild(checkTarget);

                var tools = make('div', 'it-queue-row-tools');
                tools.id = 'itQueueTools' + track.id;
                tools.hidden = expandedRow !== track.id;
                function control(parent, key, text, name, action, disabled) {
                    var b = make('button');
                    b.type = 'button';
                    b.textContent = text;
                    b.disabled = !!disabled;
                    b.dataset.queueControl = key;
                    b.setAttribute('data-row-id', track.id);
                    b.setAttribute('aria-label', name + ' ' + track.title);
                    b.addEventListener('click', action);
                    parent.appendChild(b);
                    return b;
                }
                var toggle = control(li, 'tools', '•••', 'Actions for', function () {
                    var previous = $('itQueueTools' + expandedRow);
                    if (previous && previous !== tools) {
                        previous.hidden = true;
                        previous.previousElementSibling.setAttribute('aria-expanded', 'false');
                    }
                    tools.hidden = !tools.hidden;
                    expandedRow = tools.hidden ? null : track.id;
                    toggle.setAttribute('aria-expanded', String(!tools.hidden));
                });
                toggle.setAttribute('aria-controls', tools.id);
                toggle.setAttribute('aria-expanded', String(!tools.hidden));
                control(tools, 'up', '↑', 'Move up', () => moveTrack(track.id, i - 1), i === 0);
                control(tools, 'down', '↓', 'Move down', () => moveTrack(track.id, i + 1), i === state.queue.length - 1);
                if ($('itTrackActions')) control(tools, 'options', 'Options', 'Options for', () => window.itTrackOptions?.(track));
                control(tools, 'remove', 'Remove', 'Remove', () => removeTracks([track.id]));
                li.appendChild(tools);
                list.appendChild(li);
            });
            host.appendChild(list);
        }
        renderAvailableTracks(host);
        filterQueue();
        const pending = state.queue.slice(state.index);
        queueKnown = pending.every(t => t.duration > 0);
        queueSeconds = pending.reduce((sum, t) => sum + (Number(t.duration) || 0), 0);
        updateQueueTime();
        if (focusedId) {
            var selector = '[data-row-id="' + focusedId + '"]';
            var replacement = focusedAction && host.querySelector(selector + '[data-queue-control="' + focusedAction + '"]');
            if (replacement?.disabled) replacement = host.querySelector(selector + '[data-queue-control="tools"]');
            if (!replacement) replacement = host.querySelector('[data-queue-track="' + focusedId + '"]');
            if (!replacement || replacement.closest('[hidden]')) replacement = $('itQueueFilter') || $('itTabQueue');
            replacement?.focus({ preventScroll: true });
            replacement?.scrollIntoView?.({ block: 'nearest' });
        }
    }

    $('sigResetFilter')?.addEventListener('click', function () {
        var input = $('itQueueFilter');
        input.value = '';
        filterQueue();
        input.focus();
    });
    function filterQueue() {
        var term = ($('itQueueFilter')?.value || '').toLowerCase().trim();
        if ($('sigResetFilter')) $('sigResetFilter').hidden = !term;
        var matches = 0, hidden = 0;
        document.querySelectorAll('#itQueue [data-queue-id]').forEach(row => {
            row.hidden = !!term && !row.dataset.search.includes(term);
            if (!row.hidden) matches++;
            else if (queueSelection.has(Number(row.dataset.queueId))) hidden++;
        });
        var count = queueSelection.size;
        var status = !state.queue.length ? 'Queue is empty' : term
            ? (matches ? matches + ' of ' + state.queue.length + ' shown' : 'No matching songs') : '';
        if (count) status += (status ? ' · ' : '') + count + ' selected' + (hidden ? ' · ' + hidden + ' hidden' : '');
        if ($('itQueueCount')?.textContent !== status) setText('itQueueCount', status);
        var actions = $('itQueueSelection');
        if (actions) {
            actions.hidden = !count;
            actions.querySelector('[data-queue-op="next"]').disabled = count === 1 && queueSelection.has(state.queue[state.index]?.id);
        }
        var manage = $('itQueueManage');
        if (manage) {
            manage.hidden = !state.queue.length || count > 0;
            if (count > 0) manage.open = false;
            manage.querySelector('[data-queue-op="played"]').disabled = state.index === 0;
            manage.querySelector('[data-queue-op="clear"]').textContent = 'Clear entire queue (' + state.queue.length + ')';
        }
        var undoButton = document.querySelector('[data-queue-op="undo"]');
        if (undoButton) undoButton.disabled = !undoQueue;
    }

    function clearSelection() {
        queueSelection.clear();
        document.querySelectorAll('#itQueue input:checked').forEach(input => { input.checked = false; });
        filterQueue();
        $('itQueueFilter')?.focus();
    }

    function queueTargets(op) {
        if (op === 'played') return state.queue.slice(0, state.index);
        if (op === 'clear' || op === 'save-all') return state.queue;
        return state.queue.filter(track => queueSelection.has(track.id));
    }

    $('itQueueFilter')?.addEventListener('input', filterQueue);
    document.addEventListener('click', async function (e) {
        var op = e.target.closest?.('[data-queue-op]')?.dataset.queueOp;
        if (!op) return;
        if (op === 'undo') { undo(); $('itQueueFilter')?.focus(); return; }
        if (op === 'deselect') { clearSelection(); return; }
        var tracks = queueTargets(op);
        if (!tracks.length) return;
        if (op === 'save' || op === 'save-all') { window.itSavePlaylist?.(tracks.slice()); return; }
        if (op === 'next') {
            appendTracks(tracks, true);
            clearSelection();
            return;
        }
        if (!['played', 'clear', 'remove'].includes(op)) return;

        // Snapshot IDs before the dialog. Playback or another queue source can change them.
        var ids = tracks.map(t => t.id);
        var total = ids.length + (ids.length === 1 ? ' song' : ' songs');
        var title = op === 'clear' ? 'Clear the entire queue?' : op === 'played' ? 'Clear played songs?' : 'Remove selected songs?';
        var message = op === 'clear' ? 'Playback will stop. This removes ' + total + ', including songs outside the filter.'
            : 'Remove ' + total + ' from the queue? ' + tracks.map(t => t.title + ' — ' + t.artist).join(' • ');
        var approved = window.itFeedback ? await window.itFeedback.ask(title, message, op === 'clear' ? 'Clear queue' : 'Remove')
            : window.confirm(title + '\n' + message);
        if (!approved) return;
        var current = queueTargets(op);
        if (ids.length !== current.length || current.some((t, i) => t.id !== ids[i])) {
            notice('The queue changed. Review the songs and try again.');
            return;
        }
        var manage = $('itQueueManage');
        if (manage) manage.open = false;
        removeTracks(ids);
        $('itQueueFilter')?.focus();
        window.itAnnounceStatus('Removed ' + total + '. Undo is available.');
    });

    function updateNowPlaying() {
        var host = document.getElementById('itNowPlaying');
        if (!host) return;

        var t = state.queue[state.index];
        if (!t) {
            host.textContent = 'Nothing playing';
            return;
        }

        var art = make('div', 'it-np-art it-art it-art-sq');
        if (t.hasCover) {
            var img = make('img');
            img.src = coverUrl + t.id;
            img.alt = '';
            img.onerror = () => { img.hidden = true; };
            art.appendChild(img);
        }

        var info = make('div', 'it-np-info');
        var title = make('div', 'it-np-title');
        title.textContent = t.title;
        info.appendChild(title);
        var artist = make('div', 'it-np-artist');
        artist.textContent = t.artist;
        info.appendChild(artist);

        host.textContent = '';
        host.appendChild(art);
        host.appendChild(info);
    }

    // Blind listening uses a separate native audio element so no track identity enters the dock.
    // Prevent overlapping audio (including an in-progress crossfade) in either direction.
    document.addEventListener('play', function (e) {
        if (e.target && e.target.id === 'itUnheardAudio') {
            cancelFade();
            players.forEach(function (a) { a.pause(); });
        } else if (players.indexOf(e.target) >= 0) {
            var blind = document.getElementById('itUnheardAudio');
            if (blind) blind.pause();
        }
    }, true);

    // ===== Events =====
    players.forEach(function (a) {
        a.addEventListener('play', function () { if (a !== audio) return; playing = true; failed = false; setFlow('loading'); render(); });
        a.addEventListener('playing', function () {
            if (a !== audio) return;
            if (a.paused) return;
            setFlow('playing');
            yielded = false;
            window.dispatchEvent(new CustomEvent('player:audible'));
            saveState();
            waitingOnline = false;
            clearTimeout(retryTimer);
            if ($('itPlaybackMessage')?.textContent === 'Buffering…') notice('');
            lastCurrentTime = audio.currentTime;
            var track = state.queue[state.index];
            if (track && !playbackStarted) {
                playbackStarted = true;
                announce(track);
                var panel = $('itPlayerPanel');
                if (pref('showpnl') === '1' && panel && panel.inert) showPlayerPanel('now', false);
            }
            preloadNext();
        });
        a.addEventListener('pause', function () { if (a !== audio || !a.paused) return; if (!failed) setFlow('paused'); cancelFade(); playing = false; lastCurrentTime = null; saveState(); render(); });
        a.addEventListener('ended', function () { if (a !== audio) return; setFlow('ended'); advance(); });
        a.addEventListener('timeupdate', function () { if (a !== audio) return; trackPlaybackTime(); });
        a.addEventListener('progress', function () { if (a === audio) paintBuffer(); });
        a.addEventListener('durationchange', function () { if (a !== audio) return; paintBuffer(); updateProgress(); });
        a.addEventListener('loadedmetadata', function () {
            if (a !== audio) return;
            if (resumeAt && hasDuration() && resumeAt < audio.duration - 0.5) audio.currentTime = resumeAt;
            resumeAt = 0;
            render();
        });
        a.addEventListener('waiting', function () {
            if (a !== audio || failed || a.paused) return;
            lastCurrentTime = null;
            setFlow('waiting');
            // Loading the next song must not erase the reason the previous one was skipped.
            if (!$('itPlaybackMessage')?.textContent) notice('Buffering…', false, true);
        });
        a.addEventListener('seeking', function () {
            if (a !== audio || failed) return;
            lastCurrentTime = null;
            setFlow('seeking');
        });
        a.addEventListener('seeked', function () {
            if (a !== audio || failed || a.seeking) return;
            lastCurrentTime = a.currentTime;
            if (a.paused) setFlow('paused');
            else if (a.readyState >= 3) setFlow('playing');
            else setFlow('waiting');
            updateProgress();
        });
        a.addEventListener('error', function () { if (a === audio) handleFailure(); });
    });

    document.addEventListener('click', function (e) {
        var target = e.target instanceof Element ? e.target : null;
        if (!target || target.closest('.tt-like')) return;

        var playEl = target.closest('[data-play]');
        if (playEl) {
            var trackId = parseInt(playEl.getAttribute('data-play'), 10);
            var contextIds = playEl.getAttribute('data-context-ids');
            if (contextIds) {
                playContext(trackId, contextIds.split(','));
            } else {
                playById(trackId, playEl);
            }
            return;
        }

        var tab = target.closest('[data-panel-tab]:not([data-action])');
        if (tab) { showPlayerPanel(tab.getAttribute('data-panel-tab'), true); return; }

        var act = target.closest('[data-action]');
        if (!act) return;
        switch (act.getAttribute('data-action')) {
            case 'retry': attempts = 0; retry(); break;
            case 'dismiss': notice(''); break;
            case 'mute': toggleMute(); break;
            case 'toggle': toggle(); break;
            case 'next': goTo(manualNext(), true); break;
            case 'prev': prev(); break;
            case 'shuffle': toggleShuffle(); break;
            case 'repeat': toggleRepeat(); break;
            case 'like': toggleFavorite(); break;
            case 'show-panel':
                panelOpener = act;
                showPlayerPanel(act.getAttribute('data-panel-tab'), true);
                break;
            case 'close-panel': closePlayerPanel(); break;
        }
    });

    function updateQueueTime() {
        const count = state.queue.length;
        const label = count + (count === 1 ? ' song' : ' songs');
        const time = queueKnown ? ' · ' + fmt(Math.max(0, queueSeconds - Math.floor(checkpoint()))) + ' remaining' : '';
        setText('itQueuedTime', count ? label + time : '');
    }

    function showPlayerPanel(tab, focusTab) {
        var panel = document.getElementById('itPlayerPanel');
        var selected = tab === 'queue' ? 'queue' : 'now';
        if (!panel) return;
        document.body.classList.add('it-panel-open');
        panel.setAttribute('aria-hidden', 'false');
        panel.inert = false;
        Array.prototype.forEach.call(document.querySelectorAll('[data-panel-tab]'), function (button) {
            var active = button.getAttribute('data-panel-tab') === selected;
            button.classList.toggle('active', active);
            if (button.getAttribute('role') === 'tab') {
                button.setAttribute('aria-selected', String(active));
                button.tabIndex = active ? 0 : -1;
                if (focusTab && active) button.focus({ preventScroll: true });
            } else {
                button.setAttribute('aria-expanded', 'true');
            }
        });
        document.querySelectorAll('.it-player-panel-body').forEach(function (body) {
            var active = body.id === (selected === 'queue' ? 'itPanelQueue' : 'itPanelNow');
            body.classList.toggle('active', active);
            body.hidden = !active;
        });
        if (selected === 'queue' && state.queue.length > 100) renderQueue();
        else if (selected === 'queue') updateQueueTime();
    }

    function closePlayerPanel() {
        var panel = $('itPlayerPanel');
        if (!panel || panel.inert) return;
        var returnFocus = panel.contains(document.activeElement);
        var opener = panelOpener || document.querySelector('[data-action="show-panel"][data-panel-tab="queue"]');
        if (opener?.offsetWidth === 0) opener = document.querySelector('.hf-open') || opener;
        if (returnFocus) (state.queue.length ? opener : $('mainContent'))?.focus({ preventScroll: true });
        document.body.classList.remove('it-panel-open');
        panel.setAttribute('aria-hidden', 'true');
        panel.inert = true;
        document.querySelectorAll('[data-action="show-panel"]').forEach(function (button) {
            button.setAttribute('aria-expanded', 'false');
        });
        panelOpener = null;
        if ($('hfReturn')) $('hfReturn').hidden = true;
    }

    // This drawer is non-modal. If keyboard navigation leaves a full-width
    // panel, reveal the destination instead of trapping focus behind the panel.
    document.addEventListener('focusin', function (e) {
        var panel = $('itPlayerPanel');
        if (!panel || panel.inert || panel.contains(e.target) || e.target.closest('dialog[open]')) return;
        if (panel.offsetWidth >= window.innerWidth - 1) closePlayerPanel();
    });

    document.addEventListener('keydown', function (e) {
        var panel = $('itPlayerPanel');
        if (panel && !panel.inert && panel.contains(e.target) && !e.defaultPrevented) {
            if (e.key === 'Escape') {
                e.preventDefault();
                var rowTools = $('itQueueTools' + expandedRow);
                if (rowTools && rowTools.parentElement.contains(e.target)) {
                    rowTools.previousElementSibling.click();
                    rowTools.previousElementSibling.focus();
                    return;
                }
                closePlayerPanel();
                return;
            }
            var tab = e.target.closest('[role="tab"]');
            if (tab && !e.ctrlKey && !e.altKey && !e.metaKey && !e.shiftKey) {
                var selected = tab.getAttribute('data-panel-tab');
                switch (e.key) {
                    case 'Home': selected = 'now'; break;
                    case 'End': selected = 'queue'; break;
                    case 'ArrowLeft':
                    case 'ArrowRight': selected = selected === 'now' ? 'queue' : 'now'; break;
                    default: return;
                }
                e.preventDefault();
                showPlayerPanel(selected, true);
                return;
            }
        }
        if (e.target.closest?.('dialog[open], audio, video, .st-frame') || pref('keyson') !== '1') return;
        if (e.defaultPrevented || e.ctrlKey || e.metaKey || e.altKey) return;

        var t = e.target;
        var tag = t && t.tagName ? t.tagName : '';
        if (tag === 'AUDIO' || tag === 'VIDEO' || tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || (t && t.isContentEditable)) return;
        var onControl = tag === 'BUTTON' || tag === 'A' || tag === 'SUMMARY';
        var started = !!audio.getAttribute('src');

        switch (e.key) {
            case ' ':
                if (onControl || !started) return;
                e.preventDefault();
                toggle();
                break;
            case 'n': case 'N': goTo(manualNext(), true); break;
            case 'p': case 'P': prev(); break;
            case 'r': case 'R': toggleRepeat(); break;
            case 's': case 'S': toggleShuffle(); break;
            case 'l': case 'L': toggleFavorite(); break;
            case 'm': case 'M': toggleMute(); break;
            case 'ArrowRight': if (started) { e.preventDefault(); seekBy(5); } break;
            case 'ArrowLeft': if (started) { e.preventDefault(); seekBy(-5); } break;
            case 'ArrowUp': if (e.shiftKey) { e.preventDefault(); setVolume(userVolume + 0.1); } break;
            case 'ArrowDown': if (e.shiftKey) { e.preventDefault(); setVolume(userVolume - 0.1); } break;
        }
    });

    function prefsChanged() {
        prefCache = null;
        if (privateSession !== (pref('priv') === '1')) {
            resetQueueTools();
        }
        if (privateSession && pref('priv') !== '1') {
            // A private queue must never become the next public snapshot.
            removeTracks(state.queue.map(t => t.id), false);
            privateSession = false;
            loadState();
            loadQueueFromPage();
            refreshTracks(state.queue.slice());
        }
        privateSession = pref('priv') === '1';
        var repeat = pref('rep');
        if (['0', '1', '2'].indexOf(repeat) >= 0 && repeat !== repeatPreference) {
            state.repeat = repeat;
            repeatPreference = repeat;
        }
        applyFx();
        preloadNext();
        render();
        saveState();
    }
    window.addEventListener('it-prefs', prefsChanged);
    window.addEventListener('storage', function (e) {
        // prefs.js updates its snapshot and notifies every subscriber together.
        if (!window.itPrefs && e.key === prefsKey) prefsChanged();
        if (e.key === storageKey && !playing) yielded = true;
    });

    // Keep pointer previews local. Keyboard and assistive input commit immediately.
    function bindRange(range) {
        if (!range) return;
        range.addEventListener('pointerdown', e => {
            if (e.button > 0 || !hasDuration()) return;
            draggedRange = range;
            range.setPointerCapture?.(e.pointerId);
        });
        range.addEventListener('input', () => {
            if (draggedRange !== range) {
                seekToValue(range.value);
                finishSeeking();
                return;
            }
            if (!hasDuration()) return;
            seeking = true;
            seekPreviewTime = audio.duration * Number(range.value) / 100;
            updateProgress();
        });
        function complete(event) {
            if (draggedRange !== range) return;
            draggedRange = null;
            if (seeking && event.type !== 'pointercancel') seekToValue(range.value);
            finishSeeking();
        }
        ['change', 'pointerup', 'pointercancel', 'lostpointercapture', 'blur'].forEach(name => range.addEventListener(name, complete));
    }
    bindRange($('itSeek'));
    bindRange($('itFullSeek'));

    var volume = document.getElementById('itVolume');
    if (volume) {
        volume.addEventListener('input', function () { setVolume(Number(volume.value)); });
    }

    window.addEventListener('favorite:changed', function (event) {
        var detail = event.detail || {};
        var track = state.queue.find(function (item) { return item.id === Number(detail.trackId); });
        if (!track || typeof detail.liked !== 'boolean') return;
        track.likeChanged = true;
        track.liked = detail.liked;
        if (Number.isInteger(detail.count)) track.likes = detail.count;
        render();
    });

    window.addEventListener('it:init-page', loadQueueFromPage);

    // ===== Helpers =====
    function $(id) { return document.getElementById(id); }
    function setText(id, text) { var el = $(id); if (el) el.textContent = text; }
    function make(tag, cls) { var el = document.createElement(tag); if (cls) el.className = cls; return el; }
    function fmt(sec) {
        var m = Math.floor(sec / 60), r = Math.floor(sec % 60);
        return m + ':' + (r < 10 ? '0' : '') + r;
    }
    function hasDuration() { return isFinite(audio.duration) && audio.duration > 0; }

    function loadQueueFromPage() {
        var source = document.querySelectorAll('#itInitialQueue li');
        if (!source.length) { render(); return; }
        var pageQueue = Array.prototype.map.call(source, function (item) {
            return trackFromElement(parseInt(item.getAttribute('data-id'), 10), item);
        }).filter(function (track) { return Number.isInteger(track.id) && track.id > 0; });

        if (!state.queue.length) {
            state.queue = pageQueue;
            var startId = parseInt(document.getElementById('itPlayer').getAttribute('data-start'), 10);
            var startIndex = state.queue.findIndex(function (track) { return track.id === startId; });
            state.index = startIndex >= 0 ? startIndex : 0;
        } else {
            pageQueue.forEach(function (pageTrack) {
                var existing = state.queue.find(function (track) { return track.id === pageTrack.id; });
                if (existing) Object.assign(existing, pageTrack);
            });
        }
        render();
        saveState();
    }

    // Expanded controls use the same active audio element through crossfades.
    $('itFullVolume')?.addEventListener('input', function () { setVolume(Number(this.value)); });
    function setSpeed(value) {
        if (!Number.isFinite(value) || value < 0.5 || value > 2) return;
        speed = value;
        players.forEach(a => { a.playbackRate = speed; });
        if ($('itSpeed')) $('itSpeed').value = String(speed);
        updateProgress();
        saveState();
    }
    $('itSpeed')?.addEventListener('change', function () { setSpeed(Number(this.value)); });
    $('itLoop')?.addEventListener('click', function () {
        if (stopAfter) { notice('Turn off End of song before setting a loop.'); return; }
        if (!hasDuration()) { notice('Start a song first.'); return; }
        if (loopEnd !== null) {
            loopStart = loopEnd = null;
            this.textContent = 'Set loop start';
        } else if (loopStart === null) {
            loopStart = audio.currentTime;
            this.textContent = 'Set end from ' + fmt(loopStart);
        } else if (audio.currentTime > loopStart + 0.3) {
            loopEnd = audio.currentTime;
            // Finish a pending scrub before jumping back. Overlapping seeks can stall audio.
            if (audio.seeking) {
                const target = audio, marker = sequence, end = loopEnd;
                target.addEventListener('seeked', function () {
                    if (target === audio && marker === sequence && !failed && !target.seeking &&
                        loopEnd === end && target.currentTime >= end) {
                        target.currentTime = loopStart;
                    }
                }, { once: true });
            } else audio.currentTime = loopStart;
            this.textContent = 'Clear loop';
        } else notice('Move past the start of the loop first.');
        renderNextStop();
    });
    $('itSleep')?.addEventListener('change', function () {
        clearInterval(sleepTimer);
        audio.volume = userVolume;
        stopAfter = this.value === '-1';
        if (stopAfter) {
            loopStart = loopEnd = null;
            setText('itLoop', 'Set loop start');
        }
        renderNextStop();
        if (Number(this.value) <= 0) return;
        sleepEnd = Date.now() + Number(this.value) * 60000;
        sleepTimer = setInterval(() => {
            var left = sleepEnd - Date.now();
            if (left > 5000) return;
            if (crossing) cancelFade();
            audio.volume = userVolume * Math.max(0, left / 5000);
            if (left <= 0) {
                clearInterval(sleepTimer);
                this.value = '0';
                audio.pause();
                audio.volume = userVolume;
            }
        }, 200);
    });

    function spectrum() {
        buildGraph();
        if (!fx) return null;
        applyFx();
        if (!analyzer) {
            analyzer = ctx.createAnalyser();
            analyzer.fftSize = 256;
            fx.master.connect(analyzer);
        }
        return analyzer;
    }

    // ===== Initialization =====
    window.addEventListener('pagehide', saveState);
    loadState();
    if ($('itSpeed')) $('itSpeed').value = String(speed);
    refreshTracks(state.queue.slice());
    loadQueueFromPage();
    render();

    // Expose player API for other modules
    window.itPlayer = {
        playTrack: function (id, contextIds, artist) {
            if (Array.isArray(contextIds)) playContext(id, contextIds);
            else window.itPlayTrack(id, contextIds, artist);
        },
        addToQueue: addToQueue,
        appendTracks: appendTracks,
        moveTrack: moveTrack,
        removeTracks: removeTracks,
        undoQueue: undo,
        trackFromElement: trackFromElement,
        playList: playList,
        resolveTracks: async function (ids) {
            const records = await requestTracks(playerRoot.getAttribute('data-metadata-url'), ids.map(id => ['ids', id]));
            return ids.map(id => records.find(t => t.id === id && t.isPublic)).filter(Boolean);
        },
        resumeQueue: function (tracks, trackId, position, autoplay, name) {
            const index = tracks.findIndex(t => t.id === trackId);
            if (index < 0 || isPrivate()) throw Error('Song no longer available.');
            state.shuffle = false;
            normalOrder = [];
            resetQueueTools();
            state.queue = tracks;
            sourceName = name;
            sourcePlaylistId = null;
            goTo(index, autoplay, position);
        },
        notice: notice,
        spectrum: spectrum,
        followRoom: function (enabled) {
            followingRoom = enabled;
            if (enabled) {
                cancelFade();
                loopStart = loopEnd = null;
                setText('itLoop', 'Set loop start');
            }
        },
        switchBacking: switchBacking,
        backing: () => audio._backing,
        usingSaver: () => !!audio.getAttribute('src')?.endsWith('?saver=true'),
        seekBy: seekBy,
        source: () => sourceName,
        sourcePlaylist: () => sourcePlaylistId,
        setSpeed: setSpeed,
        checkpoint: checkpoint,
        details: () => refreshTracks(state.queue.slice(state.index, state.index + 1)),
        updateFromPage: loadQueueFromPage,
        togglePlay: toggle,
        toggleShuffle: toggleShuffle,
        toggleRepeat: toggleRepeat,
        toggleFavorite: toggleFavorite,
        toggleMute: () => toggleMute(),
        setVolume: value => { if (Number.isFinite(value)) setVolume(value); },
        getControls: () => ({ shuffle: state.shuffle, repeat: state.repeat, muted, volume: userVolume }),
        playQueueIndex: i => {
            if (Number.isInteger(i) && i >= 0 && i < state.queue.length) goTo(i, true);
        },
        play: function () { if (audio.paused || failed) toggle(); },
        pause: () => pause(),
        yieldPlayback: () => pause(true),
        isPrivate: isPrivate,
        seekTo: function (seconds) {
            if (!hasDuration() || !Number.isFinite(seconds)) return;
            seekToValue(100 * seconds / audio.duration);
            finishSeeking();
            saveState();
        },
        next: function () { goTo(manualNext(), true); },
        previous: prev,
        getState: function () { return JSON.parse(JSON.stringify(state)); },
        isPlaying: function () { return playing; },
        getCurrentTrack: function () { return state.queue[state.index] || null; },
        getPlaybackFlow: () => flow,
        getPlaybackPosition: playbackPosition
    };

    updateProgress();
    render();
})();
