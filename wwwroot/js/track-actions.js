(function () {
    'use strict';
    const player = window.itPlayer;
    const dialog = document.getElementById('itTrackActions');
    if (!dialog || !player) return;
    const form = document.getElementById('itSaveTracks');
    const choice = document.getElementById('itPlaylistChoice');
    const name = document.getElementById('itPlaylistName');
    const feedback = document.getElementById('itPlaylistFeedback');
    const details = document.getElementById('itTrackDetails');
    const detailsBase = details.href;
    let selection = [], dialogVersion = 0, listVersion = 0;

    async function request(url, payload) {
        const options = { credentials: 'same-origin', redirect: 'manual', headers: { Accept: 'application/json' } };
        if (payload) {
            options.method = 'POST';
            options.headers.RequestVerificationToken = form.querySelector('[name=__RequestVerificationToken]').value;
            options.headers['Content-Type'] = 'application/json';
            options.body = JSON.stringify(payload);
        }
        const response = await (window.itRead || fetch)(url, options);
        if (window.itCheckSessionExpired(response)) throw new Error('Please sign in again.');
        const body = await response.json().catch(() => null);
        if (!response.ok || !body?.ok) throw new Error(body?.message || 'Could not save or load these songs.');
        return body;
    }

    function updateChoice() {
        const creating = choice.value === '0';
        name.required = creating;
        name.disabled = !creating;
        name.parentElement.hidden = !creating;
    }
    choice.addEventListener('change', updateChoice);
    async function open(tracks, single) {
        if (!tracks.length) { player.notice('Select a song first.'); return; }
        const version = ++dialogVersion;
        selection = tracks;
        document.getElementById('itActionTitle').textContent = single ? tracks[0].title : 'Save ' + tracks.length + (tracks.length === 1 ? ' song' : ' songs');
        document.getElementById('itSongOptions').hidden = !single;
        const url = new URL(detailsBase);
        url.searchParams.set('id', tracks[0].id);
        details.href = url.href;
        const report = document.getElementById('itTrackReport');
        if (report) {
            const target = new URL(report.href);
            target.searchParams.set('trackId', tracks[0].id);
            report.href = target.href;
        }
        feedback.textContent = '';
        choice.length = 1;
        choice.value = '0';
        name.value = '';
        updateChoice();
        dialog.showModal();
        try {
            let offset = 0;
            while (dialog.open && version === dialogVersion) {
                const page = new URL(form.dataset.choices, document.baseURI);
                page.searchParams.set('offset', offset);
                const { data } = await request(page);
                if (version !== dialogVersion) return;
                data.forEach(p => choice.add(new Option(p.name + (p.isPublic ? ' · Public' : ' · Private'), p.id)));
                if (data.length < 60) break;
                offset += data.length;
            }
        } catch (err) {
            if (version === dialogVersion) feedback.textContent = err.message;
        }
    }
    window.itTrackOptions = track => open([track], true);
    window.itSavePlaylist = tracks => open(tracks, false);
    details.addEventListener('click', () => dialog.close());

    form.addEventListener('submit', async e => {
        e.preventDefault();
        const version = dialogVersion;
        const submit = form.querySelector('[type=submit]');
        if (submit.disabled) return;
        submit.disabled = true;
        feedback.textContent = '';
        form.setAttribute('aria-busy', 'true');
        try {
            const result = await request(form.dataset.save, {
                playlistId: Number(choice.value), name: name.value.trim(), trackIds: selection.map(t => t.id)
            });
            if (version === dialogVersion) {
                dialog.close();
                if (window.itFeedback) window.itFeedback.notify(result.message, 'playlist');
                else player.notice(result.message);
            }
        } catch (err) {
            if (version === dialogVersion) feedback.textContent = err.message;
        }
        finally {
            form.removeAttribute('aria-busy');
            submit.disabled = false;
        }
    });

    async function share(url, title) {
        try {
            if (navigator.share) await navigator.share({ url, title });
            else { await navigator.clipboard.writeText(url); player.notice('Link copied.'); }
        } catch (err) { if (err.name !== 'AbortError') window.prompt('Copy link', url); }
    }
    dialog.addEventListener('click', e => {
        const op = e.target.closest('[data-song-option]')?.dataset.songOption;
        if (!op) return;
        dialog.close();
        if (op === 'share') share(details.href, selection[0].title);
        else player.appendTracks(selection, op === 'next');
    });

    function read(button) { return player.trackFromElement(Number(button.dataset.play), button); }
    function visibleTracks(list) {
        const rows = [...list.querySelectorAll('tr[data-song-id]:not([hidden])')];
        if (!rows.length && list.hasAttribute('data-editor')) return [];
        const checked = rows.filter(row => row.querySelector('input:checked'));
        const buttons = rows.length ? (checked.length ? checked : rows).map(row => row.querySelector('[data-play]'))
            : list.querySelectorAll('[data-play]:not([hidden] [data-play])');
        return [...new Map(Array.from(buttons, b => [b.dataset.play, read(b)])).values()];
    }

    async function collect(list, version) {
        if (list.dataset.paged !== 'true') return visibleTracks(list);
        const url = new URL(list.dataset.listUrl || location.href, document.baseURI);
        url.searchParams.set('queue', 'true');
        const tracks = new Map();
        for (let page = 1; ; page++) {
            url.searchParams.set('page', page);
            const { data } = await request(url);
            if (version !== listVersion || !list.isConnected) return [];
            data.tracks.forEach(t => tracks.set(t.id, t));
            if (!data.hasMore) break;
            player.notice('Loading songs… ' + tracks.size);
        }
        return [...tracks.values()];
    }

    // Only take over lists that expose a complete playable context.
    document.addEventListener('click', async e => {
        const trigger = e.target.closest('[data-bulk], [data-play]');
        const list = trigger?.closest('[data-track-list]');
        if (!list || (list.hasAttribute('data-single-track') && !trigger.dataset.bulk)) return;
        e.preventDefault();
        e.stopPropagation();
        const op = trigger.dataset.bulk || 'play';
        if (op === 'share') return share(location.href, list.dataset.trackList);
        const version = ++listVersion;
        try {
            const tracks = await collect(list, version);
            if (version !== listVersion || !list.isConnected) return;
            if (!tracks.length) { player.notice('No matching songs.'); return; }
            if (op === 'append' || op === 'next') player.appendTracks(tracks, op === 'next');
            if (op === 'save') open(tracks, false);
            const { trackList, playlistId } = list.dataset;
            if (op === 'shuffle') player.playList(tracks, Math.floor(Math.random() * tracks.length), trackList, true, playlistId);
            if (op === 'play') {
                const id = trigger.matches('.it-collection-play') ? null : Number(trigger.dataset.play);
                const index = id ? tracks.findIndex(t => t.id === id) : 0;
                if (index < 0) player.playList([read(trigger)], 0, trackList, false, playlistId);
                else player.playList(tracks, index, trackList, false, playlistId);
            }
        } catch (err) { player.notice(err.message); }
    }, true);

    function initEditor(editor) {
        const body = editor.querySelector('tbody');
        const rows = () => [...body.querySelectorAll('tr')];
        const ids = () => rows().map(row => Number(row.dataset.songId));
        let original = ids();
        const save = editor.querySelector('[data-save-order]');
        let saving = false;
        const positions = rows().map(row => row.querySelector('[data-position]').textContent);
        const find = editor.querySelector('[data-find-song]');
        const sort = editor.querySelector('[data-song-sort]');
        const count = editor.querySelector('[data-selection-count]');
        const play = editor.querySelector('[data-bulk="play"]');
        function describeSelection() {
            const shown = rows().filter(row => !row.hidden);
            const selected = shown.filter(row => row.querySelector('input:checked')).length;
            count.textContent = selected ? selected + ' selected' :
                shown.length ? shown.length + (shown.length === 1 ? ' song' : ' songs') : 'No matching songs';
            play.textContent = selected ? 'Play selected' : find.value.trim() ? 'Play results' : 'Play all';
            editor.querySelectorAll('[data-bulk]:not([data-bulk="share"])').forEach(button => {
                button.disabled = shown.length === 0;
            });
        }
        body.addEventListener('change', describeSelection);
        function update() {
            const term = find.value.toLowerCase().trim();
            rows().forEach((row, i) => {
                row.querySelector('[data-position]').textContent = positions[i];
                const track = row.querySelector('[data-play]').dataset;
                row.hidden = !(track.title + ' ' + track.artist + ' ' + track.genre).toLowerCase().includes(term);
                row.querySelectorAll('[data-move]').forEach(btn => {
                    const to = i + Number(btn.dataset.move);
                    btn.disabled = !!term || to < 0 || to >= body.rows.length;
                });
            });
            describeSelection();
            if (save) save.disabled = saving || ids().join() === original.join();
        }
        find.addEventListener('input', update);
        sort.addEventListener('change', () => {
            const key = sort.value;
            rows().sort((a,b) => key === 'order' ? original.indexOf(+a.dataset.songId) - original.indexOf(+b.dataset.songId)
                : a.querySelector('[data-play]').dataset[key].localeCompare(b.querySelector('[data-play]').dataset[key]))
                .forEach(row => body.appendChild(row));
            update();
        });
        editor.addEventListener('click', e => {
            const move = e.target.closest('[data-move]');
            if (!move) return;
            const row = move.closest('tr');
            if (move.dataset.move === '-1') body.insertBefore(row, row.previousElementSibling);
            else body.insertBefore(row.nextElementSibling, row);
            update();
            const next = move.disabled ? row.querySelector('[data-move]:not(:disabled)') : move;
            next?.focus();
        });
        editor.addEventListener('submit', e => {
            if (!e.target.matches('[data-remove-song]')) return;
            const title = 'Remove this song from the playlist?';
            if (window.itFeedback) window.itFeedback.confirmSubmit(e, title, 'Other playlists will stay the same.', 'Remove song');
            else if (!window.confirm(title)) e.preventDefault();
        });
        save?.addEventListener('click', async () => {
            saving = true;
            const order = ids();
            save.disabled = true;
            try {
                const result = await request(form.dataset.save, { playlistId: +editor.dataset.editor, original, trackIds: order });
                original = order;
                if (window.itFeedback) window.itFeedback.notify(result.message, 'playlist');
                else player.notice(result.message);
            } catch (err) { player.notice(err.message); }
            finally { saving = false; update(); }
        });
        update();
    }

    function decorateTracks() {
        listVersion++;
        document.querySelectorAll('#content [data-play]').forEach(button => {
            if (button.hasAttribute('data-has-menu') || button.matches('.it-collection-play,.ss-start')) return;
            button.setAttribute('data-has-menu', '');
            const more = document.createElement('button');
            more.type = 'button';
            more.className = 'it-song-more';
            more.textContent = '•••';
            more.setAttribute('aria-label', 'Options for ' + button.dataset.title);
            more.addEventListener('click', () => open([read(button)], true));
            more.setAttribute('aria-haspopup', 'dialog');
            // Keep Play and My library adjacent in both visual and keyboard order.
            if (button.parentElement.matches('.ac-spotlight .it-hero-actions')) {
                button.parentElement.append(more);
                return;
            }
            const tile = button.closest('.it-song-tile');
            if (tile) {
                tile.append(more);
                return;
            }
            const wrapper = document.createElement('div');
            wrapper.className = button.matches('.it-shelf') ? 'it-song-actions it-song-tile' : 'it-song-actions';
            button.replaceWith(wrapper);
            wrapper.append(button, more);
        });
    }
    window.addEventListener('it:vault-refreshed', decorateTracks);
    function init() {
        decorateTracks();
        document.querySelectorAll('[data-editor]').forEach(editor => {
            if (editor.querySelector('tbody')) initEditor(editor);
        });
    }
    window.addEventListener('it:init-page', init);
})();
