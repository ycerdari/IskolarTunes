(() => {
    'use strict';
    const results = '.vault[data-vault-reload="true"] [data-vault-results]';
    const menus = '.vault-menu[open]';
    let pending;
    function artwork() {
        const hero = document.querySelector('.vault-hero');
        if (!hero) return;
        const player = window.itPlayer;
        const track = player?.getCurrentTrack();
        const list = hero.closest('[data-track-list]');
        const onRecord = track && list && (list.dataset.playlistId
            ? player.sourcePlaylist() === list.dataset.playlistId
            : player.source() === list.dataset.trackList
                || (Number.isInteger(track.id) && list.querySelector('[data-play="' + track.id + '"]')));
        hero.classList.toggle('is-playing', !!onRecord && !document.hidden && player.getPlaybackFlow() === 'playing');
        const label = hero.querySelector('[data-vault-label]');
        const base = document.getElementById('itPersistentPlayer')?.dataset.coverUrl;
        const url = onRecord && track.hasCover && base ? base + track.id : '';
        if (label.dataset.src === url) return;
        label.dataset.src = url;
        label.replaceChildren();
        // Replace the entire node. Late loads for the previous song can only affect a detached image.
        if (url) {
            const image = new Image();
            image.alt = '';
            image.src = url;
            label.append(image);
        } else {
            const cover = list?.querySelector('.vault-sleeve img:not([hidden])')
                || document.querySelector('.vault-liked .vault-thumb img:not([hidden])');
            if (cover) label.append(cover.cloneNode(false));
        }
    }

    function fallback(image) {
        if (image instanceof HTMLImageElement && image.closest('.vault')) image.hidden = true;
    }
    document.addEventListener('error', event => fallback(event.target), true);
    function mount() {
        document.querySelectorAll('.vault img').forEach(image => {
            if (image.complete && !image.naturalWidth) fallback(image);
        });
        artwork();
    }
    window.addEventListener('it:init-page', mount);
    window.addEventListener('player:changed', artwork);
    window.addEventListener('player:flow', artwork);
    document.addEventListener('visibilitychange', artwork);

    function closeOthers(event) {
        document.querySelectorAll(menus).forEach(menu => {
            if (!menu.contains(event.target)) menu.open = false;
        });
    }
    document.addEventListener('click', closeOthers, true);
    document.addEventListener('focusin', closeOthers);
    document.addEventListener('keydown', event => {
        const menu = event.target.closest?.(menus);
        if (event.key === 'Escape' && menu) {
            event.preventDefault();
            menu.open = false;
            menu.querySelector('summary').focus();
        }
    });
    // Measure only open menus. Fixed controls must never cover the last action.
    function positionMenu(menu) {
        const box = menu.querySelector(':scope > div');
        if (!box) return;
        const trigger = menu.querySelector('summary').getBoundingClientRect();
        const top = document.querySelector('.it-header-persistent')?.getBoundingClientRect().bottom || 0;
        let bottom = window.innerHeight;
        for (const selector of ['.it-player-bar', '.it-bottom-nav']) {
            const bar = document.querySelector(selector)?.getBoundingClientRect();
            if (bar?.height && bar.top > 0) bottom = Math.min(bottom, bar.top);
        }
        const above = trigger.top - top - 12;
        const below = bottom - trigger.bottom - 12;
        menu.removeAttribute('data-above');
        box.style.removeProperty('--vault-offset');
        box.style.removeProperty('--vault-height');
        const rect = box.getBoundingClientRect();
        const scale = rect.width / box.offsetWidth || 1;
        const up = below < rect.height && above > below;
        menu.toggleAttribute('data-above', up);
        const shift = Math.max(12 - rect.left, Math.min(0, window.innerWidth - 12 - rect.right));
        box.style.setProperty('--vault-offset', shift / scale + 'px');
        box.style.setProperty('--vault-height', Math.max(80, (up ? above : below) / scale) + 'px');
    }
    document.addEventListener('toggle', event => {
        if (event.target.matches?.(menus)) positionMenu(event.target);
    }, true);
    window.addEventListener('resize', () => document.querySelectorAll(menus).forEach(positionMenu));

    // Only the listener's own favorites and library change here. Keep the player,
    // search field, active navigation and any dialogs outside the replacement.
    window.addEventListener('it:before-swap', () => {
        pending?.abort();
        pending = null;
    });
    window.addEventListener('favorite:changed', async event => {
        const host = document.querySelector(results);
        if (!host || typeof event.detail?.liked !== 'boolean') return;
        pending?.abort();
        const request = pending = new AbortController();
        const url = location.href;
        try {
            const response = await (window.itRead || fetch)(url, {
                signal: request.signal, credentials: 'same-origin', redirect: 'manual',
                cache: 'no-store', headers: { 'X-Partial': '1', Accept: 'text/html' }
            });
            if (window.itCheckSessionExpired?.(response)) return;
            if (!response.ok) throw new Error();
            const next = new DOMParser().parseFromString(await response.text(), 'text/html').querySelector(results);
            if (!host.isConnected || request !== pending || location.href !== url) return;
            if (!next) throw new Error();
            const focused = document.activeElement;
            const index = [...host.querySelectorAll('.tt-like')].indexOf(focused);
            // Keep keyboard position stable even if a player shortcut was used from a row.
            const oldIndex = [...host.querySelectorAll('a,button,summary')].indexOf(focused);
            const pin = host.querySelector('[data-pin]');
            if (pin) next.querySelector('[data-pin]')?.replaceWith(pin);
            const view = host.closest('.vault');
            if (view.hasAttribute('data-paged')) view.dataset.paged = next.closest('.vault').dataset.paged;
            host.replaceChildren(...next.childNodes);
            window.dispatchEvent(new Event('it:vault-refreshed'));
            mount();
            if (index >= 0) {
                const likes = host.querySelectorAll('.tt-like');
                (likes[Math.min(index, likes.length - 1)] || host).focus({ preventScroll: true });
            } else if (oldIndex >= 0) {
                const links = host.querySelectorAll('a,button,summary');
                (links[oldIndex] || host).focus({ preventScroll: true });
            }
        } catch (error) {
            if (!request.signal.aborted && host.isConnected)
                window.itPlayer?.notice('Your like was updated. Reload to refresh this list.');
        }
    });
    if (document.currentScript?.dataset.partialPage !== 'true') mount();
})();
