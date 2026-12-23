(function () {
    'use strict';
    const player = window.itPlayer;
    const panel = document.getElementById('itLyrics');
    if (!player || !panel) return;
    const list = panel.querySelector('.it-lines');
    const offset = panel.querySelector('[data-offset]');
    const follow = panel.querySelector('[data-follow]');
    const plain = panel.querySelector('[data-plain]');
    const dialog = document.getElementById('itExpanded');
    const sing = panel.querySelector('[data-sing]');
    const backing = panel.querySelector('[data-backing]');
    const chords = panel.querySelector('[data-chords]');
    const count = panel.querySelector('.it-count-in');
    const resume = document.getElementById('hfCurrentLine');
    function manualScroll() {
        if (plain.checked || !follow.checked || sheet[0]?.milliseconds == null) return;
        follow.checked = false;
        resume.hidden = false;
    }
    list.addEventListener('wheel', manualScroll, { passive: true });
    list.addEventListener('touchmove', manualScroll, { passive: true });
    list.addEventListener('keydown', e => {
        if (['ArrowDown', 'ArrowUp', 'PageDown', 'PageUp', 'Home', 'End'].includes(e.key)) manualScroll();
    });
    resume.addEventListener('click', () => {
        follow.checked = true;
        render();
        follow.focus({ preventScroll: true });
    });
    let instrumental;
    let sheet = [], current, active = -1, request = 0;

    function highlight(position) {
        if (!dialog.open || !panel.open || current !== position.trackId || plain.checked || sheet[0]?.milliseconds == null) return;
        const ms = position.seconds * 1000 + Math.max(-5000, Math.min(5000, Number(offset.value)));
        const next = sheet.findLastIndex(line => line.milliseconds <= ms);
        const wait = Math.ceil((sheet[0].milliseconds - ms) / 1000);
        count.textContent = panel.classList.contains('it-sing') && wait > 0 && wait <= 4 ? String(wait) : '';
        if (next === active) return;
        list.children[active]?.removeAttribute('aria-current');
        active = next;
        const cue = list.children[active];
        if (!cue) return;
        cue.setAttribute('aria-current', 'true');
        if (follow.checked) list.scrollTop = cue.offsetTop - (list.clientHeight - cue.clientHeight) / 2;
    }
    function render() {
        active = -1;
        count.textContent = '';
        const timed = sheet[0]?.milliseconds != null;
        resume.hidden = !timed || plain.checked || follow.checked;
        panel.querySelector('.it-tool-row').hidden = !timed && !instrumental;
        sing.hidden = !timed;
        for (const control of [follow, plain, offset]) control.closest('label').hidden = !timed;
        chords.closest('label').hidden = !sheet.length;
        list.replaceChildren();
        if (!sheet.length) list.textContent = 'No lyrics published for this song.';
        for (const line of sheet) {
            const node = document.createElement(timed && !plain.checked ? 'button' : 'p');
            const chord = line.text.match(/^\{([A-G][a-zA-Z0-9#♭+\/-]{0,15})\}\s*(.+)$/);
            if (chord && chords.checked) {
                const name = document.createElement('strong');
                name.textContent = chord[1] + '  ';
                node.append(name);
            }
            node.append(chord ? chord[2] : line.text);
            if (node.tagName === 'BUTTON') node.onclick = () => player.seekTo(Math.max(0, (line.milliseconds - Number(offset.value)) / 1000));
            list.append(node);
        }
        highlight(player.getPlaybackPosition());
    }
    async function load() {
        const id = player.getCurrentTrack()?.id;
        if (!dialog.open || !panel.open || !id || id === current) return;
        current = id;
        backing.hidden = true;
        instrumental = null;
        const version = ++request;
        sheet = [];
        offset.value = '0';
        render();
        list.textContent = 'Loading lyrics…';
        try {
            const response = await (window.itRead || fetch)(panel.dataset.url + id, { redirect: 'manual' });
            if (window.itCheckSessionExpired(response) || !response.ok) throw Error();
            const { data } = await response.json();
            if (version !== request) return;
            instrumental = data.instrumentalId;
            backing.hidden = !instrumental;
            backing.setAttribute('aria-pressed', String(!!player.backing()));
            sheet = data.lines;
            render();
        } catch {
            if (version !== request) return;
            list.textContent = 'Lyrics unavailable. Reopen to retry.';
        }
    }
    offset.addEventListener('change', () => { offset.value = String(Math.max(-5000, Math.min(5000, Number(offset.value)))); });
    panel.addEventListener('toggle', () => {
        if (!panel.open) { request++; current = null; }
        else load();
    });
    dialog.addEventListener('toggle', () => {
        if (!dialog.open) { request++; current = null; }
        else load();
    });
    window.addEventListener('player:changed', load);
    window.addEventListener('player:progress', e => highlight(e.detail));
    sing.onclick = () => {
        const enabled = panel.classList.toggle('it-sing');
        sing.setAttribute('aria-pressed', String(enabled));
        if (enabled) { follow.checked = true; plain.checked = false; }
        render();
    };
    backing.onclick = () => player.switchBacking(player.backing() ? null : instrumental);
    window.addEventListener('player:changed', () => backing.setAttribute('aria-pressed', String(!!player.backing())));
    [offset, follow, plain, chords].forEach(input => input.addEventListener('change', render));
})();
