(function () {
    'use strict';
    const $ = id => document.getElementById(id);
    const player = window.itPlayer;
    const box = $('itExpanded');
    if (!box || !player) return;
    const sleeve = $('itArtwork'), cover = $('itFullCover'), image = cover.querySelector('img');
    const canvas = $('itSpectrum');
    const lyrics = $('itLyrics'), lyricsToggle = $('acLyricsToggle');
    const dock = document.querySelector('.ac-dock-art');
    const thumb = dock.querySelector('img');
    // The app text preference can change CSS zoom without a viewport resize.
    const bar = dock.closest('.it-player-bar');
    function fitPlayer() {
        const w = bar.offsetWidth;
        bar.classList.toggle('hf-compact', w < 768);
        bar.classList.toggle('hf-narrow', w < 360);
        bar.classList.toggle('hf-tiny', w < 280);
        if (box.open) box.classList.toggle('hf-tight', box.clientWidth < 280 || (innerWidth > 767 && box.clientWidth < 768));
    }
    if (typeof ResizeObserver === 'function') {
        let fitFrame;
        const measure = new ResizeObserver(() => {
            cancelAnimationFrame(fitFrame);
            fitFrame = requestAnimationFrame(fitPlayer);
        });
        measure.observe(bar);
        measure.observe(box);
    } else window.addEventListener('resize', fitPlayer);
    fitPlayer();
    let current, technical = '', frame, touch, lastTap = 0;

    // The two designs share the existing persistent controller. These bindings
    // change presentation only, including during a gapless handoff.
    const media = matchMedia('(prefers-reduced-motion: reduce)');
    const reduced = () => media.matches || document.documentElement.hasAttribute('data-it-rmot');
    const visible = () => box.open && !document.hidden && !lyrics.open;
    const press = sleeve.querySelector('.hf-press');
    const stateLabels = { playing: 'Now playing', paused: 'Paused', waiting: 'Buffering', seeking: 'Seeking',
        loading: 'Loading', ended: 'Finished', error: 'Unavailable' };
    let rotor, ramp, targetRate = 0, reveal;
    function spin(rate, duration) {
        if (!press.animate) return;
        if (!rotor && rate) {
            rotor = press.animate([{ transform: 'rotate(0turn)' }, { transform: 'rotate(1turn)' }],
                { duration: 1800, iterations: Infinity });
            rotor.playbackRate = 0;
        }
        if (!rotor || (targetRate === rate && duration)) return;
        cancelAnimationFrame(ramp);
        targetRate = rate;
        const from = rotor.playbackRate;
        const start = performance.now();
        if (rate) rotor.play();
        function adjust(time) {
            const t = duration ? Math.min(1, Math.max(0, time - start) / duration) : 1;
            rotor.playbackRate = from + (rate - from) * t * t * (3 - 2 * t);
            if (t < 1) ramp = requestAnimationFrame(adjust);
            else if (!rate) rotor.pause();
        }
        adjust(start);
    }
    function position(progress) {
        // Pivot (456,86), center (244,250), stylus length 250 in the SVG viewBox.
        const d = Math.hypot(212, 164);
        const r = 188 - 88 * Math.max(0, Math.min(1, progress));
        const angle = Math.atan2(164, -212) - Math.acos((d*d + 250*250 - r*r) / (500*d));
        sleeve.style.setProperty('--hf-angle', angle + 'rad');
    }
    function follow(pos) {
        if (!visible() || sleeve.dataset.style !== 'vinyl') return;
        const state = player.getPlaybackFlow();
        if (!pos.duration || pos.trackId !== current || state === 'ended' || state === 'error') {
            sleeve.style.removeProperty('--hf-angle');
        } else position(pos.seconds / pos.duration);
    }
    function motion() {
        const flow = player.getPlaybackFlow();
        box.dataset.flow = flow;
        $('hfState').textContent = stateLabels[flow] || 'Now playing';
        const enabled = visible() && !reduced() && document.documentElement.dataset.itSpin !== '0'
            && (sleeve.dataset.style === 'vinyl' || (box.dataset.room === 'cinema' && sleeve.dataset.style === 'cover'));
        spin(enabled && flow === 'playing' ? 1 : 0,
            !enabled ? 0 : flow === 'playing' ? 820 : flow === 'paused' ? 560 : 0);
        follow(player.getPlaybackPosition());
        paint();
    }
    function showArtwork() {
        reveal?.cancel();
        if (visible() && !reduced() && sleeve.animate) {
            reveal = sleeve.animate([{ opacity: .35, transform: 'translateY(10px) scale(.965)' },
                { opacity: 1, transform: 'none' }], { duration: 480, easing: 'cubic-bezier(.2,.76,.2,1)' });
        }
    }
    function room(value) {
        const design = value === 'cinema' ? 'cinema' : 'midnight';
        box.dataset.room = design;
        box.querySelectorAll('[data-room-choice]').forEach(b => b.setAttribute('aria-pressed', String(b.dataset.roomChoice === design)));
        artwork(design === 'cinema' ? 'cover' : 'vinyl');
    }
    const preview = $('hfPreview');
    const range = $('itFullSeek');
    range.addEventListener('pointermove', event => {
        const { duration } = player.getPlaybackPosition();
        if (!duration || event.pointerType === 'touch') { preview.hidden = true; return; }
        const rect = range.getBoundingClientRect();
        const part = Math.max(0, Math.min(1, (event.clientX - rect.left) / rect.width));
        const sec = Math.floor(part * duration);
        preview.textContent = Math.floor(sec / 60) + ':' + String(sec % 60).padStart(2, '0');
        preview.style.left = (part * 100) + '%';
        preview.hidden = false;
    });
    range.addEventListener('pointerleave', () => { preview.hidden = true; });
    $('hfVisualizer').addEventListener('change', e => artwork(e.target.value));
    $('hfReturn').addEventListener('click', () => {
        $('itPlayerPanel').querySelector('[data-action="close-panel"]').click();
        dock.click();
        $('itFullQueue').focus();
    });
    window.addEventListener('player:flow', motion);
    window.addEventListener('player:progress', e => follow(e.detail));
    window.addEventListener('player:scrub', e => { if (visible()) position(e.detail); });
    media.addEventListener?.('change', motion);
    let savedRoom;
    try { savedRoom = localStorage.getItem('it:after-class:player-room'); } catch (_) { /* Storage is optional. */ }
    room(savedRoom);


    function paint() {
        cancelAnimationFrame(frame);
        if (!visible() || canvas.hidden || player.getPlaybackFlow() !== 'playing') return;
        const analyser = player.spectrum();
        if (!analyser) { player.notice('Visualizer unavailable on this device.'); artwork('cover'); return; }
        const bins = new Uint8Array(analyser.frequencyBinCount);
        const context = canvas.getContext('2d');
        if (!context) { artwork('cover'); return; }
        const accent = getComputedStyle(box).getPropertyValue('--it-gold').trim();
        function draw() {
            analyser.getByteFrequencyData(bins);
            context.clearRect(0, 0, 600, 600);
            if (sleeve.dataset.style === 'wave') {
                analyser.getByteTimeDomainData(bins);
                context.beginPath();
                context.strokeStyle = accent || '#f2b705';
                context.lineWidth = 5;
                bins.forEach((value, i) => context.lineTo(i * 600 / (bins.length - 1), 300 + (value - 128) * 2));
                context.stroke();
            } else if (sleeve.dataset.style === 'ring') {
                context.save();
                context.translate(300, 300);
                context.fillStyle = accent || '#f2b705';
                for (let i = 0; i < 64; i++) {
                    context.rotate(Math.PI / 32);
                    context.fillRect(-4, 104, 8, 8 + bins[i] * .68);
                }
                context.restore();
            } else for (let i = 0; i < 48; i++) {
                const h = 6 + bins[i * 2] * 1.9;
                context.fillStyle = i % 4 === 0 ? '#fff' : accent || '#f2b705';
                context.fillRect(15 + i * 12, 300 - h / 2, 8, h);
            }
            if (visible() && !canvas.hidden && !reduced() && player.getPlaybackFlow() === 'playing')
                frame = requestAnimationFrame(draw);
        }
        draw();
    }
    function artwork(mode) {
        sleeve.dataset.style = mode;
        canvas.hidden = !['spectrum', 'wave', 'ring'].includes(mode);
        cover.hidden = !canvas.hidden;
        box.querySelectorAll('[data-art]').forEach(b => b.setAttribute('aria-pressed', String(b.dataset.art === mode)));
        $('hfVisualizer').value = canvas.hidden ? '' : mode;
        motion();
        showArtwork();
    }

    function link(node, base, id, label) {
        node.textContent = label || '';
        if (!id) { node.removeAttribute('href'); return; }
        const template = base.includes('__artist__');
        const url = new URL(base.replace('__artist__', encodeURIComponent(id)), document.baseURI);
        if (!template) url.searchParams.set('id', id);
        node.href = url.href;
    }

    async function metadata(id) {
        await player.details();
        if (current !== id) return;
        const url = new URL(box.dataset.info, document.baseURI);
        url.searchParams.set('id', id);
        try {
            const res = await (window.itRead || fetch)(url, { credentials: 'same-origin', redirect: 'manual' });
            if (window.itCheckSessionExpired(res) || !res.ok) return;
            const { data } = await res.json();
            if (current !== id) return;
            technical = data.saver && player.usingSaver() ? 'Data saver · MP3 · 96 kbps' : [data.bitrate && data.bitrate + ' kbps', data.sampleRate && data.sampleRate / 1000 + ' kHz']
                .filter(Boolean).join(' · ');
            update();
        } catch (_) { /* Technical details are optional during playback. */ }
    }

    // Keep artwork and its ambient light in sync, even after a failed cover request.
    let lastSource = null;
    function syncCover(track) {
        const id = track?.id;
        const key = String(Math.abs(Number(id) || 0) % 5);
        dock.dataset.sleeve = box.dataset.sleeve = key;
        box.style.setProperty('--hf-tint', String((Number(id) || 0) * 47 % 360));
        const src = track?.hasCover ? $('itPersistentPlayer').dataset.coverUrl + id : '';
        if (lastSource === src) return;
        lastSource = src;
        box.style.removeProperty('--it-sleeve');
        thumb.hidden = image.hidden = true;
        if (!src) {
            image.removeAttribute('src');
            thumb.removeAttribute('src');
            return;
        }
        image.src = src;
    }
    image.addEventListener('load', () => {
        if (!lastSource || image.getAttribute('src') !== lastSource) return;
        thumb.src = lastSource;
        thumb.hidden = image.hidden = false;
        box.style.setProperty('--it-sleeve', 'url("' + image.src + '")');
    });
    image.addEventListener('error', () => {
        thumb.hidden = image.hidden = true;
        box.style.removeProperty('--it-sleeve');
    });
    lyricsToggle.addEventListener('click', () => {
        lyrics.open = !lyrics.open;
        lyricsToggle.setAttribute('aria-expanded', String(lyrics.open));
        motion();
    });
    function update() {
        const t = player.getCurrentTrack();
        syncCover(t);
        if (!box.open) return;
        if (!t) { box.close(); return; }
        if (current !== t.id) {
            current = t.id;
            technical = '';
            preview.hidden = true;
            showArtwork();
            follow(player.getPlaybackPosition());
            metadata(t.id);
        }
        $('itSource').textContent = player.source() || 'IskolarTunes';
        $('itFullTitle').textContent = t.title;
        link($('itFullArtist'), box.dataset.artist, t.artistId, t.artist);
        link($('itFullAlbum'), box.dataset.album, t.releaseId, t.album);
        $('itFullAlbum').hidden = !t.releaseId;
        $('itFeatured').textContent = t.featuredArtists ? 'feat. ' + t.featuredArtists : '';
        const format = player.backing() ? 'Instrumental' : technical.startsWith('Data saver') ? '' : t.fileFormat;
        $('itTechnical').textContent = [t.genre, t.college, format, player.backing() ? '' : technical].filter(Boolean).join(' · ');
    }
    update();
    document.addEventListener('click', e => {
        if (e.target.closest('[data-expand-player]') && player.getCurrentTrack()) {
            box.showModal();
            fitPlayer();
            box.scrollTop = 0;
            update();
            motion();
        }
    });
    box.addEventListener('click', e => {
        const b = e.target.closest('button, a');
        if (!b) return;
        if (b.matches('[data-collapse-player],a')) box.close();
        if (b.dataset.skip) player.seekBy(Number(b.dataset.skip));
        if (b.dataset.art) artwork(b.dataset.art);
        if (b.dataset.roomChoice) {
            if (lyrics.open) lyricsToggle.click();
            room(b.dataset.roomChoice);
            try { localStorage.setItem('it:after-class:player-room', box.dataset.room); } catch (_) { /* Keep in memory. */ }
        }
        if (b.id === 'itFullQueue') {
            box.close();
            document.querySelector('.it-player-bar [data-panel-tab="queue"]').click();
            $('hfReturn').hidden = false;
        }
        if (b.id === 'itFullSave') window.itSavePlaylist([player.getCurrentTrack()]);
        if (b.id === 'itFullMore') window.itTrackOptions(player.getCurrentTrack());
    });
    box.addEventListener('close', () => {
        if (box.open) return;
        current = null;
        motion();
    });
    $('itTrackDetails').addEventListener('click', () => box.close());
    document.addEventListener('visibilitychange', motion);
    window.addEventListener('it-prefs', motion);
    window.addEventListener('player:changed', update);
    sleeve.addEventListener('pointerdown', e => { touch = [e.clientX, e.clientY]; });
    sleeve.addEventListener('pointercancel', () => { touch = null; });
    sleeve.addEventListener('pointerup', e => {
        if (!touch) return;
        const dx = e.clientX - touch[0], dy = e.clientY - touch[1];
        touch = null;
        if (Math.abs(dx) > 60 && Math.abs(dx) > Math.abs(dy)) {
            if (dx < 0) player.next(); else player.previous();
        } else if (Math.abs(dy) < 15 && Math.abs(dx) < 15) {
            const rect = sleeve.getBoundingClientRect();
            if (Date.now() - lastTap < 350) {
                player.seekBy(e.clientX < rect.left + rect.width / 2 ? -10 : 10);
                lastTap = 0;
            } else lastTap = Date.now();
        }
    });
})();
