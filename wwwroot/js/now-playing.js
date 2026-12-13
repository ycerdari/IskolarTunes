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
    let current, technical = '', frame, touch, lastTap = 0;

    function paint() {
        cancelAnimationFrame(frame);
        if (!box.open || lyrics.open || canvas.hidden || document.hidden) return;
        const analyser = player.spectrum();
        if (!analyser) { player.notice('Visualizer unavailable on this device.'); artwork('cover'); return; }
        const bins = new Uint8Array(analyser.frequencyBinCount);
        const context = canvas.getContext('2d');
        function draw() {
            analyser.getByteFrequencyData(bins);
            context.clearRect(0, 0, 600, 600);
            const accent = getComputedStyle(box).getPropertyValue('--it-gold').trim();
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
            if (box.open && !canvas.hidden && document.documentElement.dataset.itRmot === undefined
                && !matchMedia('(prefers-reduced-motion: reduce)').matches) frame = requestAnimationFrame(draw);
        }
        draw();
    }
    function artwork(mode) {
        sleeve.dataset.style = mode;
        canvas.hidden = !['spectrum', 'wave', 'ring'].includes(mode);
        cover.hidden = !canvas.hidden;
        box.querySelectorAll('[data-art]').forEach(b => b.setAttribute('aria-pressed', String(b.dataset.art === mode)));
        paint();
    }

    function link(node, base, id, label) {
        node.textContent = label || '';
        if (!id) { node.removeAttribute('href'); return; }
        const url = new URL(base, document.baseURI);
        url.searchParams.set('id', id);
        node.href = url.href;
    }

    async function metadata(id) {
        await player.details();
        if (current !== id) return;
        const url = new URL(box.dataset.info, document.baseURI);
        url.searchParams.set('id', id);
        try {
            const res = await fetch(url, { credentials: 'same-origin', redirect: 'manual' });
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
        paint();
    });
    function update() {
        const t = player.getCurrentTrack();
        syncCover(t);
        if (!box.open) return;
        if (!t) { box.close(); return; }
        if (current !== t.id) {
            current = t.id;
            technical = '';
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
            box.scrollTop = 0;
            update();
            paint();
        }
    });
    box.addEventListener('click', e => {
        const b = e.target.closest('button, a');
        if (!b) return;
        if (b.matches('[data-collapse-player],a')) box.close();
        if (b.dataset.skip) player.seekBy(Number(b.dataset.skip));
        if (b.dataset.art) artwork(b.dataset.art);
        if (b.id === 'itFullQueue') {
            box.close();
            document.querySelector('.it-player-bar [data-panel-tab="queue"]').click();
        }
        if (b.id === 'itFullSave') window.itSavePlaylist([player.getCurrentTrack()]);
        if (b.id === 'itFullMore') window.itTrackOptions(player.getCurrentTrack());
    });
    box.addEventListener('close', () => { cancelAnimationFrame(frame); current = null; });
    $('itTrackDetails').addEventListener('click', () => box.close());
    document.addEventListener('visibilitychange', paint);
    window.addEventListener('it-prefs', paint);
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
