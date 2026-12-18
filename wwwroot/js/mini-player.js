(() => {
    'use strict';
    const player = window.itPlayer;
    const template = document.getElementById('itMiniTemplate');
    if (!player || !template) return;

    const launchers = document.querySelectorAll('[data-mini-player]');
    const expanded = document.getElementById('itExpanded');
    const dock = document.getElementById('sigDock');
    const covers = document.getElementById('itPersistentPlayer').dataset.coverUrl;
    let active, opening = false;

    function markOpen(open) {
        launchers.forEach(button => {
            button.setAttribute('aria-pressed', String(open));
            button.title = open ? 'Close mini player' : 'Open mini player';
            button.setAttribute('aria-label', button.title);
        });
    }

    function close() {
        if (!active) return;
        const { controller, view, pip } = active;
        active = null;
        controller.abort();
        view.remove();
        markOpen(false);
        if (pip && !pip.closed) pip.close();
    }

    async function toggle(event) {
        if (opening) return;
        if (active) { close(); return; }
        if (!player.getCurrentTrack()) return;
        const opener = event.currentTarget;
        let pip;
        if (window.documentPictureInPicture?.requestWindow) {
            opening = true;
            try {
                // Keep the browser's own Back to tab button alongside its close control.
                pip = await window.documentPictureInPicture.requestWindow({
                    width: 340, height: 350, disallowReturnToOpener: false
                });
            } catch {
                // Permission, platform or embedding restrictions can prevent a floating window.
            } finally { opening = false; }
        }
        if (!player.getCurrentTrack() || pip?.closed) { pip?.close(); return; }
        mount(opener, pip);
    }

    function mount(opener, pip) {
        const doc = pip ? pip.document : document;
        const controller = new AbortController();
        const options = { signal: controller.signal };
        const view = doc.importNode(template.content.firstElementChild, true);
        const find = selector => view.querySelector(selector);
        const button = name => find('[data-mini="' + name + '"]');
        const fromExpanded = expanded.contains(opener);
        active = { controller, view, pip };
        if (pip) {
            doc.title = 'IskolarTunes · Mini player';
            doc.documentElement.lang = document.documentElement.lang;
            doc.documentElement.classList.add('it-mini-window');
            // Reuse this same-origin stylesheet without a second network request.
            const style = document.getElementById('itMiniStyle');
            if (style.sheet) {
                const copy = doc.createElement('style');
                copy.textContent = Array.from(style.sheet.cssRules, rule => rule.cssText).join('\n');
                doc.head.append(copy);
            } else {
                doc.head.append(style.cloneNode());
            }
            pip.addEventListener('pagehide', () => {
                if (active?.pip === pip) {
                    active.pip = null;
                    close();
                }
            }, options);
        } else {
            if (expanded.open) expanded.close();
            view.classList.add('it-mini-inline');
            button('close').hidden = false;
            button('back').querySelector('span').textContent = 'Back to player';
            button('back').setAttribute('aria-label', 'Back to player');
            // An in-page card must never get stranded behind a modal player.
            expanded.addEventListener('toggle', () => { if (expanded.open) close(); }, options);
        }

        function back() {
            if (pip) window.focus();
            close();
            if (!pip && fromExpanded && !expanded.open) dock.querySelector('[data-expand-player]').click();
            const target = expanded.open ? expanded : dock;
            target.querySelector('[data-mini-player]').focus({ preventScroll: true });
        }
        const actions = {
            back,
            close: () => {
                close();
                dock.querySelector('[data-mini-player]').focus({ preventScroll: true });
            },
            prev: player.previous, next: player.next, toggle: player.togglePlay,
            shuffle: player.toggleShuffle, repeat: player.toggleRepeat, like: player.toggleFavorite,
            mute: player.toggleMute
        };
        for (const [key, action] of Object.entries(actions)) {
            const control = button(key);
            control.title = control.getAttribute('aria-label');
            control.addEventListener('click', () => action());
        }
        doc.addEventListener('keydown', event => {
            if (event.key !== 'Escape' || event.defaultPrevented || (!pip && doc.querySelector('dialog[open]'))) return;
            event.preventDefault();
            back();
        }, options);

        const art = find('img');
        const title = find('strong');
        const artist = find('.it-mini-meta span');
        const volume = find('.it-mini-sound input');
        const seek = find('.it-mini-seek');
        const elapsed = find('.it-mini-time span:first-child');
        const total = find('.it-mini-time span:last-child');
        const status = find('[role=status]');
        let source, trackId, scrubbing = false;
        art.addEventListener('load', () => {
            if (source && art.src === source) {
                view.style.setProperty('--mini-cover', 'url("' + source + '")');
                art.hidden = false;
            }
        });
        art.addEventListener('error', () => {
            art.hidden = true;
            view.style.removeProperty('--mini-cover');
        });

        function label(key, text) {
            const control = button(key);
            control.title = text;
            control.setAttribute('aria-label', text);
        }
        function sound({ muted, volume: level }) {
            volume.value = level;
            button('mute').setAttribute('aria-pressed', String(muted));
            label('mute', muted ? 'Unmute' : 'Mute');
        }
        volume.addEventListener('input', () => {
            player.setVolume(volume.valueAsNumber);
            if (volume.valueAsNumber && player.getControls().muted) player.toggleMute();
        });
        function sync() {
            const track = player.getCurrentTrack();
            if (!track) { close(); return; }
            if (trackId !== track.id) scrubbing = false;
            trackId = track.id;
            const src = track.hasCover ? new URL(covers + track.id, document.baseURI).href : '';
            if (source !== src) {
                source = src;
                art.hidden = true;
                view.style.removeProperty('--mini-cover');
                if (src) art.src = src;
                else art.removeAttribute('src');
            }
            const name = track.title || 'Untitled';
            const credit = track.artist || 'IskolarTunes';
            if (title.textContent !== name) title.textContent = title.title = name;
            if (artist.textContent !== credit) artist.textContent = artist.title = credit;
            const { repeat, shuffle } = player.getControls();
            const playing = player.isPlaying();
            view.classList.toggle('is-playing', playing);
            label('toggle', playing ? 'Pause' : 'Play');
            button('shuffle').setAttribute('aria-pressed', String(shuffle));
            button('repeat').setAttribute('aria-pressed', String(repeat !== '0'));
            button('repeat').classList.toggle('is-one', repeat === '2');
            label('repeat', 'Repeat ' + (repeat === '2' ? 'one' : repeat === '1' ? 'all' : 'off'));
            button('like').setAttribute('aria-pressed', String(!!track.liked));
            label('like', track.liked ? 'Remove from favorites' : 'Add to favorites');
            progress(player.getPlaybackPosition());
        }

        function flow() {
            const state = player.getPlaybackFlow();
            status.textContent = ({ loading: 'Loading', waiting: 'Buffering', error: 'Unavailable',
                paused: 'Paused', ended: 'Finished' })[state] || '';
            view.classList.toggle('is-error', state === 'error');
        }
        function clock(seconds) {
            return Math.floor(seconds / 60) + ':' + String(Math.floor(seconds % 60)).padStart(2, '0');
        }
        function progress(position) {
            const duration = position.trackId === trackId ? position.duration : 0;
            seek.disabled = !duration;
            if (!scrubbing) seek.value = duration ? 100 * position.seconds / duration : 0;
            const current = scrubbing ? duration * seek.valueAsNumber / 100 : position.seconds;
            seek.style.setProperty('--progress', seek.value + '%');
            const time = clock(current);
            const length = duration ? clock(duration) : '—';
            if (time !== elapsed.textContent || length !== total.textContent) {
                elapsed.textContent = time;
                total.textContent = length;
                seek.setAttribute('aria-valuetext', time + ' of ' + length);
            }
        }
        seek.addEventListener('input', () => {
            scrubbing = true;
            progress(player.getPlaybackPosition());
        });
        seek.addEventListener('change', () => {
            const position = player.getPlaybackPosition();
            if (scrubbing && position.trackId === trackId) player.seekTo(position.duration * seek.valueAsNumber / 100);
            scrubbing = false;
            progress(player.getPlaybackPosition());
        });
        seek.addEventListener('pointercancel', () => {
            scrubbing = false;
            progress(player.getPlaybackPosition());
        });

        function theme() {
            const root = document.documentElement;
            view.dataset.theme = root.dataset.bsTheme;
            view.toggleAttribute('data-reduced', root.hasAttribute('data-it-rmot'));
            view.toggleAttribute('data-contrast', root.hasAttribute('data-it-hic'));
        }
        // Only this control surface lives in the other document. The opener keeps
        // ownership of both crossfade audio elements, the queue and play history.
        window.addEventListener('it:theme-changed', theme, options);
        window.addEventListener('it-prefs', theme, options);
        window.addEventListener('player:changed', sync, options);
        window.addEventListener('player:flow', flow, options);
        window.addEventListener('player:sound', e => sound(e.detail), options);
        window.addEventListener('player:progress', e => progress(e.detail), options);
        theme();
        sync();
        flow();
        sound(player.getControls());
        doc.body.append(view);
        markOpen(true);
        if (!pip) button('toggle').focus({ preventScroll: true });
    }

    launchers.forEach(button => button.addEventListener('click', toggle));
    window.addEventListener('pagehide', close);
})();
