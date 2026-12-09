(function () {
    'use strict';
    function update(position) {
        var page = document.querySelector('[data-story-track]');
        if (!page) return;
        var match = position && Number(position.trackId) === Number(page.dataset.storyTrack)
            && Number.isFinite(position.seconds);
        var chapters = Array.from(page.querySelectorAll('[data-story-start]'));
        var active = -1;
        if (match) chapters.forEach(function (chapter, i) {
            if (Number(chapter.dataset.storyStart) <= position.seconds) active = i;
        });
        chapters.forEach(function (chapter, i) {
            if (i === active) chapter.setAttribute('aria-current', 'step');
            else chapter.removeAttribute('aria-current');
            var marker = chapter.querySelector('.it-story-current');
            if (marker) marker.hidden = i !== active;
        });
        var status = page.querySelector('[data-story-now]');
        if (status) {
            var seconds = match ? Math.max(0, Math.floor(position.seconds)) : 0;
            var timestamp = Math.floor(seconds / 60) + ':' + String(seconds % 60).padStart(2, '0');
            var text = !match ? 'Play this song to follow along.' : timestamp + (active < 0 ? ' · Before first chapter' : ' · Chapter ' + (active + 1) + ' of ' + chapters.length);
            if (status.textContent !== text) status.textContent = text;
        }
    }
    function refresh() {
        var player = window.itPlayer;
        update(player && typeof player.getPlaybackPosition === 'function' ? player.getPlaybackPosition() : null);
    }
    window.addEventListener('player:progress', function (event) { update(event.detail); });
    window.addEventListener('player:changed', refresh);
    window.addEventListener('it:init-page', refresh);
    refresh();
})();
