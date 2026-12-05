window.itAnnounceStatus = function (message) {
    var status = document.getElementById('itRequestStatus');
    if (!status) {
        status = document.createElement('div');
        status.id = 'itRequestStatus';
        status.className = 'visually-hidden';
        status.setAttribute('role', 'status');
        status.setAttribute('aria-live', 'polite');
        document.body.appendChild(status);
    }
    status.textContent = '';
    window.setTimeout(function () { status.textContent = message; }, 0);
};

(function () {
    var navigating = false;

    function updateNavigationState() {
        var current = new URL(window.location.href);
        document.querySelectorAll('.it-tabs [data-nav]').forEach(function (link) {
            var target = new URL(link.href, current.href);
            var active = target.pathname === current.pathname
                || (target.pathname !== '/' && current.pathname.indexOf(target.pathname + '/') === 0);
            link.classList.toggle('active', active);
            if (active) link.setAttribute('aria-current', 'page');
            else link.removeAttribute('aria-current');
        });
    }

    function setFavoriteCount(count) {
        var link = document.getElementById('itLibraryLink');
        if (link && Number.isInteger(count) && count >= 0) link.textContent = count > 0 ? 'Library (' + count + ')' : 'Library';
    }

    async function refreshFavoriteCount() {
        var link = document.getElementById('itLibraryLink');
        var url = link && link.getAttribute('data-favorite-count-url');
        if (!url) return;
        try {
            var response = await fetch(url, { credentials: 'same-origin', redirect: 'manual', headers: { Accept: 'application/json' } });
            if (window.itCheckSessionExpired && window.itCheckSessionExpired(response)) return;
            if (!response.ok) throw new Error('Favorite count request failed with status ' + response.status);
            var body = await response.json();
            var data = body && body.data ? body.data : body;
            if (!data || !Number.isInteger(data.count) || data.count < 0) throw new Error('Favorite count response was invalid.');
            setFavoriteCount(data.count);
        } catch (error) {
            console.error(error);
            window.itAnnounceStatus('Could not refresh the Library count.');
        }
    }

    window.addEventListener('favorite:changed', function (event) {
        var detail = event.detail || {};
        if (Number.isInteger(detail.favoriteCount)) setFavoriteCount(detail.favoriteCount);
    });

    function loadPageScripts(parsed) {
        return Array.prototype.reduce.call(parsed.querySelectorAll('script[src]'), function (chain, source) {
            return chain.then(function () {
                var src = new URL(source.getAttribute('src'), window.location.href).href;
                var exists = Array.prototype.some.call(document.scripts, function (script) { return script.src === src; });
                if (exists) return;
                return new Promise(function (resolve, reject) {
                    var script = document.createElement('script');
                    script.src = src;
                    script.onload = resolve;
                    script.onerror = reject;
                    document.body.appendChild(script);
                });
            });
        }, Promise.resolve());
    }

    async function navigate(url, options, addHistory, redirectCount) {
        if (navigating) return;
        navigating = true;
        var target = new URL(url, window.location.href);
        var requestOptions = Object.assign({
            credentials: 'same-origin',
            redirect: 'manual',
            headers: { 'X-Partial': '1', 'Accept': 'text/html' }
        }, options || {});
        requestOptions.headers = Object.assign({}, requestOptions.headers, { 'X-Partial': '1', 'Accept': 'text/html' });

        try {
            var response = await fetch(target.href, requestOptions);
            if (window.itCheckSessionExpired && window.itCheckSessionExpired(response)) {
                window.location.href = target.href;
                return;
            }
            if (response.type === 'opaqueredirect') {
                window.location.href = target.href;
                return;
            }
            if (response.status >= 300 && response.status < 400) {
                var location = response.headers.get('Location');
                if (!location) { window.location.href = target.href; return; }
                var destination = new URL(location, target.href);
                if (destination.origin !== window.location.origin || /\/(Identity\/)?Account\/Login\/?$/i.test(destination.pathname)) {
                    window.location.href = destination.href;
                    return;
                }
                if ((redirectCount || 0) >= 3) throw new Error('Too many partial-navigation redirects.');
                navigating = false;
                await navigate(destination.href, { method: 'GET', headers: { 'X-Partial': '1', 'Accept': 'text/html' } }, addHistory, (redirectCount || 0) + 1);
                return;
            }
            if (!response.ok) throw new Error('Page request failed with status ' + response.status);

            var parsed = new DOMParser().parseFromString(await response.text(), 'text/html');
            var nextContent = parsed.getElementById('content');
            var content = document.getElementById('content');
            if (!nextContent || !content) { window.location.href = target.href; return; }

            content.replaceChildren.apply(content, Array.from(nextContent.childNodes));
            if (parsed.title) document.title = parsed.title;
            await loadPageScripts(parsed);
            if (addHistory === 'replace') window.history.replaceState({ partial: true }, '', target.href);
            else if (addHistory) window.history.pushState({ partial: true }, '', target.href);
            updateNavigationState();
            window.initPage();
            if (target.hash) document.getElementById(decodeURIComponent(target.hash.slice(1)))?.scrollIntoView();
            else window.scrollTo(0, 0);
        } catch (error) {
            console.error(error);
            window.itAnnounceStatus('Could not load this page. Please try again.');
        } finally {
            navigating = false;
        }
    }

    document.addEventListener('click', function (event) {
        var target = event.target instanceof Element ? event.target : null;
        var link = target && target.closest('a[data-nav]');
        if (!link || event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || link.target || link.hasAttribute('download')) return;
        var url = new URL(link.href, window.location.href);
        if (url.origin !== window.location.origin) return;
        event.preventDefault();
        navigate(url.href, { method: 'GET' }, true, 0);
    });

    document.addEventListener('submit', function (event) {
        var form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.matches('form[data-nav]')) return;
        event.preventDefault();
        var method = (form.method || 'get').toUpperCase();
        var url = new URL(form.action, window.location.href);
        var options = { method: method };
        if (method === 'GET') {
            new URLSearchParams(new FormData(form)).forEach(function (value, key) { url.searchParams.append(key, value); });
        } else {
            options.body = new FormData(form);
            options.headers = { 'X-Partial': '1' };
        }
        var historyMode = form.dataset.navReplace === 'true' ? 'replace' : true;
        delete form.dataset.navReplace;
        navigate(url.href, options, historyMode, 0);
    });

    window.itNavigate = function (url, options, historyMode) {
        navigate(url, options || { method: 'GET' }, historyMode === undefined ? true : historyMode, 0);
    };

    window.addEventListener('popstate', function () { navigate(window.location.href, { method: 'GET' }, false, 0); });
    window.initPage = function () {
        if (window.itPlayer && typeof window.itPlayer.updateFromPage === 'function') window.itPlayer.updateFromPage();
        window.dispatchEvent(new Event('it:init-page'));
        refreshFavoriteCount();
    };

    window.initPage();
})();

// ===== Theme toggle =====
(function () {
    var root = document.documentElement;
    var btn = document.getElementById('themeToggle');
    if (!btn) return;

    function refresh() {
        var dark = root.getAttribute('data-bs-theme') === 'dark';
        var label = dark ? 'Switch to light mode' : 'Switch to dark mode';
        btn.setAttribute('aria-label', label);
        btn.setAttribute('title', label);
    }

    btn.addEventListener('click', function () {
        var next = root.getAttribute('data-bs-theme') === 'dark' ? 'light' : 'dark';
        root.setAttribute('data-bs-theme', next);
        try { localStorage.setItem('it-theme', next); } catch (e) { }
        refresh();
    });

    refresh();
})();
/**
 * */
// ===== Home player (only runs when the Home page has tracks) =====
(function () {
    var app = document.getElementById('itPlayer');
    if (!app || window.itPlayer) return;

    var tracks = Array.prototype.map.call(app.querySelectorAll('#itInitialQueue li'), function (li) {
        return {
            id: parseInt(li.getAttribute('data-id'), 10),
            title: li.getAttribute('data-title') || '',
            artist: li.getAttribute('data-artist') || '',
            genre: li.getAttribute('data-genre') || '',
            liked: li.getAttribute('data-liked') === '1',
            likes: parseInt(li.getAttribute('data-likes'), 10) || 0
        };
    });
    if (!tracks.length) return;

    var tokenInput = app.querySelector('input[name="__RequestVerificationToken"]');
    var token = tokenInput ? tokenInput.value : '';
    var audioUrl = app.getAttribute('data-audio-url');
    var playUrl = app.getAttribute('data-play-url');
    var likeUrl = app.getAttribute('data-like-url');

    // Two audio elements, so the next song can start while the current one ends
    // (this is what makes crossfade and gapless possible).
    var players = [new Audio(), new Audio()];
    players.forEach(function (a) { a.preload = 'none'; });
    var audio = players[0]; // the one you hear
    var spare = players[1]; // the next one, preloaded

    var cur = 0, playing = false, shuffle = false, failed = false, recordedFor = null;
    var upcoming;            // undefined = not decided yet, -1 = the queue ends here, else the next index
    var crossing = false, fadeTimer = null, fadeGuard = null;
    var userVolume = 1, muted = false;

    var start = parseInt(app.getAttribute('data-start'), 10);
    for (var s = 0; s < tracks.length; s++) { if (tracks[s].id === start) cur = s; }

    function $(id) { return document.getElementById(id); }
    function setText(id, text) { var el = $(id); if (el) el.textContent = text; }
    function make(tag, cls) { var el = document.createElement(tag); if (cls) el.className = cls; return el; }
    function fmt(sec) {
        var m = Math.floor(sec / 60), r = Math.floor(sec % 60);
        return m + ':' + (r < 10 ? '0' : '') + r;
    }
    function hasDuration() { return isFinite(audio.duration) && audio.duration > 0; }

    function postForm(url, id) {
        var body = new URLSearchParams();
        body.set('__RequestVerificationToken', token);
        body.set('id', id);
        return fetch(url, {
            method: 'POST',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
            body: body.toString(),
            credentials: 'same-origin',
            redirect: 'manual'
        });
    }

    // ---- Settings (read from the saved per-user preferences) ----
    var DEFAULTS = {
        autoplay: '1', rep: '0', xfade: '0', gapless: '0', norm: '0',
        eq: '0', mono: '0', showpnl: '0', keyson: '1', announce: '1'
    };
    var prefCache = null;

    function pref(key) {
        if (!prefCache && window.itPrefs) prefCache = window.itPrefs.read();
        var v = prefCache ? prefCache[key] : undefined;
        return v === undefined || v === null ? DEFAULTS[key] : String(v);
    }

    // ---- Sound effects (equalizer, mono, normalize) ----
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
            if (eq === 0 && !mono && !norm) return; // nothing to change: play straight through
            buildGraph();
            if (!fx) return;
        }

        var p = EQ_PRESETS[eq] || EQ_PRESETS[0];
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

    // ---- Which song comes next ----
    function randomOther() {
        if (tracks.length === 1) return 0;
        var r;
        do { r = Math.floor(Math.random() * tracks.length); } while (r === cur);
        return r;
    }

    // Used by the Next button: always moves on.
    function manualNext() {
        if (tracks.length === 1) return 0;
        return shuffle ? randomOther() : (cur + 1) % tracks.length;
    }

    function similarAfterEnd() {
        var genre = tracks[cur].genre;
        var pool = [];
        for (var i = 0; i < tracks.length; i++) {
            if (i !== cur && genre && tracks[i].genre === genre) pool.push(i);
        }
        return pool.length ? pool[Math.floor(Math.random() * pool.length)] : 0;
    }

    // Used when a song ends on its own: follows Default repeat and Autoplay.
    function peekNext() {
        if (upcoming !== undefined) return upcoming;
        var n = tracks.length;
        var rep = pref('rep');
        var idx;

        if (rep === '2') idx = cur;                                   // repeat one
        else if (n === 1) idx = (rep === '1' || pref('autoplay') === '1') ? 0 : -1;
        else if (shuffle) idx = randomOther();
        else if (cur < n - 1) idx = cur + 1;
        else if (rep === '1') idx = 0;                                // repeat all
        else if (pref('autoplay') === '1') idx = similarAfterEnd();   // keep going
        else idx = -1;                                                // the queue ends

        upcoming = idx;
        return idx;
    }

    // ---- Loading, crossfade and gapless ----
    function setSrc(a, id) {
        if (a._id === id && a.getAttribute('src')) return;
        a._id = id;
        a.src = audioUrl + id;
    }

    function leadSeconds() {
        var x = Number(pref('xfade')) || 0;
        if (x > 0) return x;
        return pref('gapless') === '1' ? 0.06 : 0;
    }

    function preloadNext() {
        if (crossing || leadSeconds() <= 0) return;
        var nx = peekNext();
        if (nx < 0) return;
        spare.preload = 'auto';
        setSrc(spare, tracks[nx].id);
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

        cur = idx;
        failed = false;
        recordedFor = null;
        upcoming = undefined;

        setSrc(inc, tracks[idx].id);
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
    }

    // Checks every 50 ms whether the next song should start now.
    function tick() {
        if (crossing || !playing || !hasDuration()) return;
        var lead = leadSeconds();
        if (lead <= 0) return;
        if (audio.duration - audio.currentTime > lead + 0.05) return;
        var nx = peekNext();
        if (nx < 0) return;
        crossTo(nx, (Number(pref('xfade')) || 0) > 0 ? lead : 0);
    }
    setInterval(tick, 50);

    // ---- Basic controls ----
    function tryPlay() {
        applyFx();
        var p = audio.play();
        if (p && p.catch) {
            p.catch(function (err) {
                if (err && err.name === 'AbortError') return;
                playing = false;
                failed = true;
                render();
            });
        }
    }

    function goTo(i, autoplay) {
        cancelFade();
        cur = i;
        failed = false;
        recordedFor = null;
        upcoming = undefined;

        var id = tracks[i].id;
        var same = audio._id === id && !!audio.getAttribute('src');
        setSrc(audio, id);
        if (same) { try { audio.currentTime = 0; } catch (e) { } }
        audio.volume = userVolume;

        updateProgress();
        if (autoplay) tryPlay();
        render();
    }

    function advance() {
        var nx = peekNext();
        if (nx < 0) { playing = false; render(); return; }
        goTo(nx, true);
    }

    function toggle() {
        if (!audio.getAttribute('src')) { goTo(cur, true); return; }
        if (audio.paused) tryPlay(); else audio.pause();
    }

    function playById(id) {
        for (var i = 0; i < tracks.length; i++) {
            if (tracks[i].id === id) {
                if (i === cur && audio.getAttribute('src')) toggle(); else goTo(i, true);
                return;
            }
        }
    }

    window.itPlayTrack = function (id, title, artist) {
        id = parseInt(id, 10);
        if (!Number.isInteger(id) || id <= 0) return;

        var i = tracks.findIndex(function (track) { return track.id === id; });
        if (i < 0) {
            tracks.push({ id: id, title: title || '', artist: artist || '', genre: '', liked: false, likes: 0 });
            i = tracks.length - 1;
        }
        goTo(i, true);
    };

    function prev() {
        if (audio.getAttribute('src') && audio.currentTime > 3) { audio.currentTime = 0; return; }
        goTo((cur - 1 + tracks.length) % tracks.length, true);
    }

    function seekBy(sec) {
        if (!hasDuration()) return;
        audio.currentTime = Math.max(0, Math.min(audio.duration, audio.currentTime + sec));
    }

    function setVolume(v) {
        userVolume = Math.max(0, Math.min(1, v));
        if (!crossing) { audio.volume = userVolume; spare.volume = userVolume; }
    }

    function toggleMute() {
        muted = !muted;
        players.forEach(function (a) { a.muted = muted; });
    }

    function toggleShuffle() {
        shuffle = !shuffle;
        upcoming = undefined;
        render();
    }

    function like() {
        var t = tracks[cur];
        postForm(likeUrl, t.id)
            .then(function (r) {
                if (window.itCheckSessionExpired(r)) return null;
                if (!r.ok) throw new Error('like request failed');
                return r.json();
            })
            .then(function (d) {
                if (!d) return;
                if (typeof d.liked !== 'boolean' || !Number.isInteger(d.count))
                    throw new Error('invalid like response');
                t.liked = d.liked;
                t.likes = d.count;
                render();
            })
            .catch(function () { window.itAnnounceStatus('Could not update the like. Please try again.'); });
    }

    // ---- Things that happen when a song starts ----
    var live = null;

    function announce(t) {
        if (pref('announce') !== '1') return;
        if (!live) {
            live = make('div', 'visually-hidden');
            live.setAttribute('role', 'status');
            live.setAttribute('aria-live', 'polite');
            document.body.appendChild(live);
        }
        live.textContent = '';
        setTimeout(function () { live.textContent = 'Now playing: ' + t.title + ' by ' + t.artist; }, 50);
    }

    function showPanel() {
        if (pref('showpnl') !== '1') return;
        var card = document.querySelector('section[aria-label="Now playing"]');
        if (!card) return;
        var r = card.getBoundingClientRect();
        if (r.top >= 0 && r.bottom <= window.innerHeight) return;
        var calm = document.documentElement.hasAttribute('data-it-rmot')
            || (window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches);
        card.scrollIntoView({ behavior: calm ? 'auto' : 'smooth', block: 'center' });
    }

    function recordPlay() {
        var t = tracks[cur];
        if (recordedFor === t.id) return;
        recordedFor = t.id;
        postForm(playUrl, t.id)
            .then(function (r) {
                if (window.itCheckSessionExpired(r)) return;
                if (!r.ok) throw new Error('play request failed');
            })
            .catch(function () { window.itAnnounceStatus('Could not record this play. Please try again.'); });
        announce(t);
        showPanel();
        preloadNext();
    }

    // ---- Display ----
    var seek = $('itSeek');
    function updateProgress() {
        var pct = hasDuration() ? (audio.currentTime / audio.duration) * 100 : 0;
        if (seek) { seek.value = pct; seek.style.setProperty('--p', pct + '%'); }
        setText('itTime', fmt(audio.currentTime || 0));
        setText('itDur', hasDuration() ? fmt(audio.duration) : '0:00');
    }

    function renderStops() {
        var host = $('itStops');
        if (!host) return;
        var n = Math.min(5, tracks.length);
        var w0 = Math.max(0, Math.min(cur - 2, tracks.length - n));

        host.textContent = '';
        var inner = make('div', 'it-stops-inner');
        inner.style.setProperty('--n', n);

        var line = make('div', 'it-stops-line');
        var fill = make('div', 'it-stops-fill');
        fill.style.width = (n > 1 ? ((cur - w0) / (n - 1)) * 100 : 0) + '%';
        line.appendChild(fill);
        inner.appendChild(line);

        var row = make('div', 'it-stops-row' + (n === 1 ? ' single' : ''));
        for (var j = 0; j < n; j++) {
            (function (i) {
                var t = tracks[i];
                var b = make('button', 'it-stop' + (i === cur ? ' here' : '') + (i <= cur ? ' done' : ''));
                b.type = 'button';
                b.setAttribute('aria-label', 'Play ' + t.title);

                var top = make('span', 'it-stop-top');
                if (i === cur) {
                    var jeep = make('span', 'it-jeep');
                    jeep.innerHTML = '<svg width="44" height="30" viewBox="0 0 40 26" aria-hidden="true">' +
                        '<rect x="1" y="3" width="38" height="16" rx="5" class="it-jeep-body"></rect>' +
                        '<rect x="5" y="6" width="8" height="6" rx="1" class="it-jeep-win"></rect>' +
                        '<rect x="15" y="6" width="8" height="6" rx="1" class="it-jeep-win"></rect>' +
                        '<rect x="25" y="6" width="9" height="6" rx="1" class="it-jeep-win"></rect>' +
                        '<circle cx="11" cy="21" r="4" fill="#222"></circle>' +
                        '<circle cx="30" cy="21" r="4" fill="#222"></circle></svg>';
                    top.appendChild(jeep);
                }
                b.appendChild(top);
                b.appendChild(make('span', 'it-stop-dot'));

                var name = make('span', 'it-stop-name');
                name.textContent = t.title;
                b.appendChild(name);

                var k = make('span', 'it-stop-k');
                k.textContent = 'Stop ' + (i + 1);
                b.appendChild(k);

                b.addEventListener('click', function () { goTo(i, true); });
                row.appendChild(b);
            })(w0 + j);
        }
        inner.appendChild(row);
        host.appendChild(inner);
    }

    function render() {
        var t = tracks[cur];
        var status = failed ? 'UNAVAILABLE' : (playing ? 'NOW PLAYING' : 'PAUSED');
        setText('itTicker', status + ' ► ' + t.title);

        var sub = t.artist + (t.genre ? ' · ' + t.genre : '');
        if (audio.getAttribute('src') && hasDuration()) sub += ' · ' + fmt(audio.duration);
        setText('itTickerSub', sub);

        setText('itDockTitle', t.title);
        setText('itDockArtist', t.artist);

        var label = playing ? 'Pause' : 'Play';
        Array.prototype.forEach.call(document.querySelectorAll('[data-action="toggle"]'), function (b) {
            b.setAttribute('aria-label', label);
        });
        Array.prototype.forEach.call(document.querySelectorAll('[data-label="toggle"]'), function (el) {
            el.textContent = label;
        });
        Array.prototype.forEach.call(document.querySelectorAll('[data-action="like"]'), function (b) {
            b.classList.toggle('on', t.liked);
            b.setAttribute('aria-pressed', t.liked ? 'true' : 'false');
            b.setAttribute('aria-label', t.liked ? 'Remove from favorites' : 'Add to favorites');
        });
        Array.prototype.forEach.call(document.querySelectorAll('[data-action="shuffle"]'), function (b) {
            b.classList.toggle('on', shuffle);
            b.setAttribute('aria-pressed', shuffle ? 'true' : 'false');
        });

        document.body.classList.toggle('it-is-playing', playing);
        renderStops();
    }

    // ---- Events (only the element you are listening to updates the screen) ----
    players.forEach(function (a) {
        a.addEventListener('play', function () { if (a !== audio) return; playing = true; failed = false; render(); });
        a.addEventListener('playing', function () { if (a !== audio) return; recordPlay(); });
        a.addEventListener('pause', function () { if (a !== audio) return; playing = false; render(); });
        a.addEventListener('ended', function () { if (a !== audio) return; advance(); });
        a.addEventListener('timeupdate', function () { if (a !== audio) return; updateProgress(); });
        a.addEventListener('loadedmetadata', function () { if (a !== audio) return; updateProgress(); render(); });
        a.addEventListener('error', function () { if (a !== audio) return; playing = false; failed = true; render(); });
    });

    if (seek) {
        seek.addEventListener('input', function () {
            if (hasDuration()) audio.currentTime = (seek.value / 100) * audio.duration;
        });
    }

    document.addEventListener('click', function (e) {
        var playEl = e.target.closest('[data-play]');
        if (playEl) { playById(parseInt(playEl.getAttribute('data-play'), 10)); return; }

        var act = e.target.closest('[data-action]');
        if (!act) return;
        switch (act.getAttribute('data-action')) {
            case 'toggle': toggle(); break;
            case 'next': goTo(manualNext(), true); break;
            case 'prev': prev(); break;
            case 'shuffle': toggleShuffle(); break;
            case 'like': like(); break;
        }
    });

    // ---- Keyboard shortcuts ----
    document.addEventListener('keydown', function (e) {
        if (pref('keyson') !== '1') return;
        if (e.defaultPrevented || e.ctrlKey || e.metaKey || e.altKey) return;

        var t = e.target;
        var tag = t && t.tagName ? t.tagName : '';
        if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || (t && t.isContentEditable)) return;
        var onControl = tag === 'BUTTON' || tag === 'A' || tag === 'SUMMARY';
        var started = !!audio.getAttribute('src');

        switch (e.key) {
            case ' ':
                // Buttons keep their own Space behaviour, and Space still scrolls until a song has started.
                if (onControl || !started) return;
                e.preventDefault();
                toggle();
                break;
            case 'n': case 'N': goTo(manualNext(), true); break;
            case 'p': case 'P': prev(); break;
            case 's': case 'S': toggleShuffle(); break;
            case 'l': case 'L': like(); break;
            case 'm': case 'M': toggleMute(); break;
            case 'ArrowRight': if (started) { e.preventDefault(); seekBy(5); } break;
            case 'ArrowLeft': if (started) { e.preventDefault(); seekBy(-5); } break;
            case 'ArrowUp': if (e.shiftKey) { e.preventDefault(); setVolume(userVolume + 0.1); } break;
            case 'ArrowDown': if (e.shiftKey) { e.preventDefault(); setVolume(userVolume - 0.1); } break;
        }
    });

    // Settings changed (here, in another tab, or synced from the server)
    function prefsChanged() {
        prefCache = null;
        upcoming = undefined;
        applyFx();
        preloadNext();
    }
    window.addEventListener('it-prefs', prefsChanged);
    window.addEventListener('storage', function (e) { if (e.key === 'it-prefs') prefsChanged(); });

    document.body.classList.add('it-has-player');
    updateProgress();
    render();
})();

// IskolarTunes: load the per-user display preferences (text size, density, accessibility).
(function () {
    var cur = document.currentScript;
    if (!cur || !cur.src) return;
    var s = document.createElement('script');
    s.src = cur.src.replace(/site\.js.*$/, 'prefs.js');
    s.defer = true;
    document.head.appendChild(s);
})();