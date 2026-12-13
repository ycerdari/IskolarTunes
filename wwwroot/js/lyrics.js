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
    let sheet = [], current, active = -1, request = 0;

    function highlight(position) {
        if (!dialog.open || !panel.open || current !== position.trackId || plain.checked || sheet[0]?.milliseconds == null) return;
        const ms = position.seconds * 1000 + Number(offset.value);
        const next = sheet.findLastIndex(line => line.milliseconds <= ms);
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
        const timed = sheet[0]?.milliseconds != null;
        panel.querySelector('.it-tool-row').hidden = !timed;
        list.replaceChildren();
        if (!sheet.length) list.textContent = 'No lyrics published for this song.';
        for (const line of sheet) {
            const node = document.createElement(timed && !plain.checked ? 'button' : 'p');
            node.textContent = line.text;
            if (node.tagName === 'BUTTON') node.onclick = () => player.seekTo(Math.max(0, (line.milliseconds - Number(offset.value)) / 1000));
            list.append(node);
        }
        highlight(player.getPlaybackPosition());
    }
    async function load() {
        const id = player.getCurrentTrack()?.id;
        if (!dialog.open || !panel.open || !id || id === current) return;
        current = id;
        const version = ++request;
        sheet = [];
        offset.value = '0';
        render();
        list.textContent = 'Loading lyrics…';
        try {
            const response = await fetch(panel.dataset.url + id, { redirect: 'manual' });
            if (window.itCheckSessionExpired(response) || !response.ok) throw Error();
            const { data } = await response.json();
            if (version !== request) return;
            sheet = data.lines;
            render();
        } catch {
            if (version !== request) return;
            list.textContent = 'Lyrics unavailable. Reopen to retry.';
            current = null;
        }
    }
    panel.addEventListener('toggle', load);
    dialog.addEventListener('toggle', load);
    window.addEventListener('player:changed', load);
    window.addEventListener('player:progress', e => highlight(e.detail));
    [offset, follow, plain].forEach(input => input.addEventListener('change', render));
})();
