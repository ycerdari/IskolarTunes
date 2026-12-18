// Discover is a read-only view of the persistent player. Both full and partial
// layouts load this file once, with the page scripts after the player.
(() => {
    'use strict';
    const player = window.itPlayer;
    if (!player?.getCurrentTrack) return;
    const reduce = window.matchMedia('(prefers-reduced-motion: reduce)');
    let page, dispose;

    const clock = seconds => {
        const n = Math.floor(Number(seconds));
        return Number.isFinite(n) && n > 0
            ? Math.floor(n / 60) + ':' + String(n % 60).padStart(2, '0') : '';
    };

    function attach(home) {
        const hero = home.querySelector('.ac-spotlight');
        const button = hero.querySelector('[data-play]');
        const label = hero.querySelector('[data-spot-label]');
        const initialLabel = label.textContent;
        const details = hero.querySelector('[data-spot-details]');
        const title = hero.querySelector('#heroTitle');
        const artist = hero.querySelector('[data-artist-base]');
        const college = hero.querySelector('[data-spot-college]');
        const time = hero.querySelector('[data-spot-time]');
        const action = button.querySelector('[data-spot-action]');
        const pressing = hero.querySelector('.ac-pressing');
        const jacket = pressing.querySelector('.ac-jacket');
        const disc = pressing.querySelector('.ac-disc');
        const covers = document.getElementById('itPersistentPlayer').dataset.coverUrl;
        const tracks = new Map();
        home.querySelectorAll('#itInitialQueue li').forEach(li => tracks.set(Number(li.dataset.id), li));
        const featured = player.trackFromElement(Number(button.dataset.play), button);
        const songs = home.querySelectorAll('.it-shelf [data-play]');
        let visible = true, recordKey, lastId, lastPlaying, lastCredit;
        let reveal = [];

        function stopReveal() {
            reveal.forEach(animation => animation.cancel());
            reveal = [];
        }

        const motionReduced = () => reduce.matches || document.documentElement.hasAttribute('data-it-rmot');

        function syncVisibility() {
            const onScreen = visible && !document.hidden;
            pressing.classList.toggle('ac-in-view', onScreen);
            if (!onScreen || motionReduced()) stopReveal();
        }

        const observer = typeof IntersectionObserver === 'function' ? new IntersectionObserver(entries => {
            visible = entries[entries.length - 1].isIntersecting;
            syncVisibility();
        }) : null;
        observer?.observe(pressing);
        document.addEventListener('visibilitychange', syncVisibility);
        reduce.addEventListener('change', syncVisibility);
        window.addEventListener('it-prefs', syncVisibility);
        syncVisibility();

        function exchange() {
            stopReveal();
            if (!visible || document.hidden || motionReduced() || !disc.animate) return;
            // Slide the pressing out while the jacket settles. The rotating label
            // has its own layer, so a pause never restarts the exchange.
            const easing = 'cubic-bezier(.2,.78,.2,1)';
            reveal = [
                disc.animate([{ transform: 'translateX(-57%)' }, { transform: 'translateX(0)' }],
                    { duration: 560, easing }),
                jacket.animate([{ opacity: .55, transform: 'translateY(4%) rotate(-2deg)' },
                    { opacity: 1, transform: 'none' }], { duration: 320, easing })
            ];
        }

        function paintRecord(id, hasCover) {
            const key = id + ':' + hasCover;
            if (recordKey === key) return;
            recordKey = key;
            // Match the dock's five fallback photographs. A stable tint also
            // distinguishes tracks that share the same album or fallback.
            pressing.dataset.sleeve = String(id % 5);
            pressing.style.setProperty('--ac-hue', String((id * 137.508) % 360));
            pressing.style.removeProperty('--ac-label-art');
            const source = hasCover ? covers + id : '';
            let image = jacket.querySelector('img');
            if (image && image.getAttribute('src') !== source) {
                image.remove();
                image = null;
            }
            if (!source) return;

            // Reuse the server-rendered image on the first visit. A late response
            // from a skipped track must never repaint the new label.
            const upload = image || new Image();
            function settle() {
                if (upload.parentNode !== jacket || key !== recordKey) return;
                if (!upload.naturalWidth) {
                    upload.remove();
                    return;
                }
                pressing.style.setProperty('--ac-label-art', 'url("' + upload.src + '") center / cover');
            }
            if (!image) {
                upload.alt = '';
                upload.decoding = 'async';
                jacket.appendChild(upload);
                upload.src = source;
            }
            if (upload.complete) settle();
            else {
                upload.addEventListener('load', settle, { once: true });
                upload.addEventListener('error', settle, { once: true });
            }
        }

        function sync() {
            if (!home.isConnected) return;
            const current = player.getCurrentTrack();
            const song = current || featured;
            const id = Number(song.id);
            if (!Number.isSafeInteger(id) || id <= 0) return;
            const playing = !!current && player.isPlaying();
            label.textContent = playing ? 'Now playing' : id === featured.id ? initialLabel : 'In your queue';
            const item = tracks.get(id);
            const artistId = song.artistId || item?.dataset.artistId;
            const hasCover = song.hasCover === true;
            const data = {
                play: String(id), title: song.title || '', artist: song.artist || '',
                college: song.college || '', genre: song.genre || '',
                duration: String(Number(song.duration) || 0), hasCover: String(hasCover)
            };
            // A render also runs for likes, repeat, shuffle and late metadata.
            // Only a new track gets a reveal, and controls keep their focus.
            const credit = JSON.stringify([data, artistId]);
            if (credit !== lastCredit) {
                Object.assign(button.dataset, data);
                const destination = new URL(details.dataset.spotDetails, document.baseURI);
                destination.searchParams.set('id', id);
                details.href = destination.href;
                title.textContent = data.title;
                title.classList.toggle('ac-long', data.title.length > 22);
                artist.textContent = data.artist;
                if (artistId) {
                    const path = artist.dataset.artistBase.replace('__artist__', encodeURIComponent(artistId));
                    const link = new URL(path, document.baseURI);
                    artist.href = link.href;
                } else {
                    artist.removeAttribute('href');
                }
                college.textContent = data.college;
                time.textContent = clock(data.duration);
                hero.querySelector('.it-song-more')?.setAttribute('aria-label', 'Options for ' + data.title);
                paintRecord(id, hasCover);
                if (lastId !== undefined && id !== lastId) exchange();
            }
            if (lastPlaying !== playing || credit !== lastCredit) {
                const verb = playing ? 'Pause' : 'Play';
                action.textContent = playing ? verb : 'Play now';
                button.setAttribute('aria-label', action.textContent + ' · ' + data.title);
                button.classList.toggle('is-current', !!current);
                pressing.classList.toggle('ac-playing', playing);
                songs.forEach(tile => {
                    const active = playing && Number(tile.dataset.play) === id;
                    tile.querySelector('[data-cut-action]').textContent = active ? 'Pause' : 'Play';
                });
            }
            lastId = id;
            lastCredit = credit;
            lastPlaying = playing;
        }

        // A failed img must leave the DOM for the existing fallback selector.
        home.querySelectorAll('.it-shelf .it-art img').forEach(image => {
            if (image.complete) {
                if (!image.naturalWidth) image.remove();
            } else image.addEventListener('error', () => image.remove(), { once: true });
        });
        window.addEventListener('player:changed', sync);
        sync();
        return () => {
            stopReveal();
            observer?.disconnect();
            document.removeEventListener('visibilitychange', syncVisibility);
            reduce.removeEventListener('change', syncVisibility);
            window.removeEventListener('it-prefs', syncVisibility);
            window.removeEventListener('player:changed', sync);
        };
    }

    function mount() {
        const next = document.querySelector('#content .ac-cinema');
        if (page === next) return;
        dispose?.();
        page = next;
        dispose = page?.querySelector('.ac-pressing') ? attach(page) : null;
    }
    window.addEventListener('it:init-page', mount);
    if (document.currentScript?.dataset.partialPage !== 'true') mount();
})();
