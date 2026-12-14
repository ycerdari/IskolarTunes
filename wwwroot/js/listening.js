(function () {
    'use strict';
    const player = window.itPlayer;
    if (!player) return;
    const listener = document.getElementById('itPersistentPlayer').dataset.listener;
    const key = 'it-pins:' + listener;
    function path() {
        const current = new URL(location.href);
        current.searchParams.delete('page');
        current.searchParams.delete('queue');
        return current.pathname + current.search;
    }
    function read() {
        try {
            const entries = JSON.parse(localStorage.getItem(key) || '[]');
            return entries.filter(item => typeof item?.title === 'string' && typeof item.href === 'string'
                && new URL(item.href, location.origin).origin === location.origin
                && /^\/(?:collections\/|playlists\/details\/\d+(?:[?#]|$))/i.test(item.href));
        } catch (_) { return []; }
    }
    function save(entries) {
        try {
            localStorage.setItem(key, JSON.stringify(entries));
            pins();
        } catch (_) { player.notice('Could not update pins on this device.'); }
    }
    function pins() {
        const button = document.querySelector('[data-pin]');
        const section = document.getElementById('itPins');
        if (!button && !section) return;
        const entries = read();
        if (button) {
            button.hidden = player.isPrivate();
            const href = path();
            const pinned = entries.some(item => item.href === href);
            button.textContent = pinned ? 'Unpin from Library' : 'Pin on this device';
            button.setAttribute('aria-pressed', String(pinned));
            button.onclick = () => save(pinned ? entries.filter(item => item.href !== href)
                : [{ title: button.dataset.pin, href }, ...entries]);
        }
        if (!section) return;
        section.hidden = player.isPrivate() || !entries.length;
        const host = section.querySelector('.it-tool-row');
        host.replaceChildren();
        if (section.hidden) return;
        for (const entry of entries) {
            const group = document.createElement('span');
            const link = document.createElement('a');
            link.href = entry.href;
            link.setAttribute('data-nav', '');
            link.textContent = entry.title;
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.textContent = '×';
            remove.setAttribute('aria-label', 'Unpin ' + entry.title);
            remove.onclick = () => save(entries.filter(item => item.href !== entry.href));
            group.append(link, remove);
            host.append(group);
        }
    }
    function updateResume() {
        const resume = document.getElementById('itContinue');
        if (!resume) return;
        const track = player.getCurrentTrack();
        const seconds = Math.floor(player.checkpoint());
        resume.hidden = !track || player.isPlaying() || seconds < 1;
        if (resume.hidden) return;
        resume.textContent = 'Continue ' + track.title + ' · ' + Math.floor(seconds / 60) + ':' + String(seconds % 60).padStart(2, '0');
        resume.onclick = player.play;
    }
    document.addEventListener('submit', e => {
        if (!e.target.matches('[data-remove-play]')) return;
        const title = 'Remove this play from history?';
        const text = 'It will also be removed from charts and listening summaries.';
        if (window.itFeedback) window.itFeedback.confirmSubmit(e, title, text, 'Remove play');
        else if (!window.confirm(title + ' ' + text)) e.preventDefault();
    });
    window.addEventListener('it:init-page', () => { pins(); updateResume(); });
    window.addEventListener('player:changed', updateResume);
    window.addEventListener('it-prefs', pins);
    window.addEventListener('storage', e => { if (e.key === key || e.key === 'it-prefs:' + listener) pins(); });
})();
