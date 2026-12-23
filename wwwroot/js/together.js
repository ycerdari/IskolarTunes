(() => {
    'use strict';
    const player = window.itPlayer;
    const dock = document.getElementById('itPersistentPlayer');
    if (!player || !dock) return;
    let dispose = () => {};
    const empty = '00000000-0000-0000-0000-000000000000';

    function init() {
        dispose();
        const page = document.getElementById('itTogether');
        if (!page) return;
        const find = name => page.querySelector('[data-' + name + ']');
        const action = name => page.querySelector('[data-sync="' + name + '"]');
        const bookmark = find('bookmark');
        const status = find('room');
        let revision, saved, code, following = false, host = false, timer, epoch = 0, active = true;
        async function api(path, data) {
            const response = await fetch(page.dataset.base + path, {
                method: data === undefined ? 'GET' : 'POST', redirect: 'manual', cache: 'no-store',
                headers: { 'Content-Type': 'application/json',
                    RequestVerificationToken: dock.querySelector('input[name=__RequestVerificationToken]').value },
                body: JSON.stringify(data), signal: AbortSignal.timeout(10000)
            });
            if (window.itCheckSessionExpired(response)) throw Error('Please sign in again.');
            const result = await response.json();
            if (!response.ok || !result.ok) throw Object.assign(Error(result.message || 'Unavailable.'), { status: response.status });
            return result.data;
        }
        function snapshot() {
            const { queue, index } = player.getState();
            if (!queue[index] || player.isPrivate()) throw Error('Select a public song outside a private session.');
            const start = Math.max(0, Math.min(index, queue.length - 60));
            return {
                ids: queue.slice(start, start + 60).map(t => t.id), trackId: queue[index].id,
                seconds: player.checkpoint(), playing: player.isPlaying(),
                speed: player.getPlaybackPosition().playbackRate
            };
        }
        async function load() {
            const data = await api('Bookmark');
            revision = data.revision;
            saved = data.state;
            action('continue').disabled = !saved || player.isPrivate();
            action('save').disabled = player.isPrivate();
            action('clear').disabled = revision === empty;
            bookmark.textContent = saved ? data.title + ' · ' + Math.floor(saved.seconds) + 's · ' +
                new Date(data.updatedAt + (data.updatedAt.endsWith('Z') ? '' : 'Z')).toLocaleString()
                : revision === empty ? 'Nothing saved yet.' : 'The saved track is currently unavailable.';
        }

        async function apply(state, seconds, playing, version, room) {
            if (player.isPrivate()) throw Error('Private session active.');
            const current = player.getState();
            const same = player.getPlaybackPosition().trackId === state.trackId &&
                current.queue[current.index]?.id === state.trackId &&
                current.queue.map(t => t.id).join() === state.ids.join();
            if (!same || !room) {
                const tracks = await player.resolveTracks(state.ids);
                if (!active || epoch !== version || player.isPrivate()) return;
                if (room) {
                    player.followRoom(true);
                    following = true;
                }
                player.resumeQueue(tracks, state.trackId, seconds, playing, room ? 'Listening room' : 'Saved queue');
                if (room) player.setSpeed(state.speed);
            } else {
                if (!following) { player.followRoom(true); following = true; }
                if (player.getPlaybackPosition().playbackRate !== state.speed) player.setSpeed(state.speed);
                if (Math.abs(player.checkpoint() - seconds) > 1.25) player.seekTo(seconds);
                if (playing !== player.isPlaying()) playing ? player.play() : player.pause();
            }
        }
        function buttons(busy) {
            action('host').disabled = action('join').disabled = busy;
            action('leave').disabled = !busy;
            action('leave').textContent = host ? 'End room' : 'Leave';
        }
        function leave(message = 'You left the room.') {
            epoch++;
            clearTimeout(timer);
            const leaving = epoch;
            const ending = host && code;
            if (ending) {
                api('End', code).then(() => {
                    if (active && epoch === leaving && message === 'You left the room.')
                        status.textContent = 'Room ended.';
                }).catch(() => {
                    if (active && epoch === leaving)
                        status.textContent = 'You left the room. We couldn’t confirm it ended.';
                });
            }
            if (following) {
                player.followRoom(false);
                player.pause();
                following = false;
            }
            code = null;
            host = false;
            status.textContent = ending && message === 'You left the room.' ? 'Ending room…' : message;
            find('room-code').textContent = '';
            buttons(false);
        }
        async function tick(version) {
            if (!active || version !== epoch) return;
            if (player.isPrivate()) { leave('Room closed for this private session.'); return; }
            try {
                if (host) {
                    const update = await api('Publish', { state: snapshot(), revision: empty, code });
                    if (!active || version !== epoch) { api('End', update.code).catch(() => {}); return; }
                    code = update.code;
                    status.textContent = 'Hosting · Share this room code privately';
                    find('room-code').textContent = code;
                } else {
                    const { state, age } = await api('Follow', code);
                    if (!active || version !== epoch) return;
                    const running = state.playing && age < 12;
                    await apply(state, state.seconds + (running ? age * state.speed : 0), running, version, true);
                    if (!active || version !== epoch) return;
                    if (player.isPrivate()) { leave('Room closed for this private session.'); return; }
                    status.textContent = age >= 12 ? 'Waiting for the host to reconnect…' : 'Following the host’s queue.';
                }
            } catch (err) {
                if (version !== epoch) return;
                if (err.status || !code) { leave(err.message); return; }
                if (following) player.pause();
                status.textContent = 'Connection interrupted. Retrying…';
            }
            if (active && version === epoch) timer = setTimeout(() => tick(version), 3000);
        }
        page.onclick = async event => {
            const op = event.target.closest('[data-sync]')?.dataset.sync;
            if (!op) return;
            if (op === 'leave') { leave(); return; }
            if (op === 'host' || op === 'join') {
                host = op === 'host';
                code = host ? null : find('code').value.trim().toUpperCase();
                if (!host && code.length !== 32) { status.textContent = 'Enter the 32-character room code.'; return; }
                find('code').value = '';
                buttons(true);
                tick(++epoch);
                return;
            }
            try {
                if (op === 'continue') {
                    if (code || host) leave();
                    await apply(saved, saved.seconds, true, epoch, false);
                    return;
                }
                if (op === 'save') await api('Save', { revision, state: snapshot() });
                if (op === 'clear') await api('Clear', revision);
                await load();
            } catch (err) { bookmark.textContent = err.message; }
        };
        function privacyChanged() {
            const blocked = player.isPrivate();
            if (blocked && (host || code || following)) leave('Room closed for this private session.');
            action('continue').disabled = blocked || !saved;
            action('save').disabled = blocked;
        }
        window.addEventListener('it-prefs', privacyChanged);
        load().catch(err => bookmark.textContent = err.message);
        dispose = () => {
            window.removeEventListener('it-prefs', privacyChanged);
            active = false;
            if (code || host) leave();
            page.onclick = null;
            dispose = () => {};
        };
    }
    window.addEventListener('it:init-page', init);
    window.addEventListener('pagehide', () => dispose());
    window.addEventListener('pageshow', event => { if (event.persisted) init(); });
})();
