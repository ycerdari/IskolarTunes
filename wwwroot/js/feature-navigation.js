(function () {
    'use strict';
    const header = document.querySelector('.it-header-persistent');
    const toggle = document.getElementById('itFeaturesToggle');
    const drawer = document.getElementById('itFeatureDrawer');
    if (!header || !toggle || !drawer) return;

    // Measure the actual chrome, including wrapped labels, phone insets and user font size.
    const navigation = document.querySelector('.it-bottom-nav');
    const dock = document.querySelector('.it-player-bar');
    function syncHeights() {
        const style = document.documentElement.style;
        style.setProperty('--it-sticky-header-h', header.offsetHeight + 'px');
        style.setProperty('--ac-nav-height', (navigation?.offsetHeight || 0) + 'px');
        style.setProperty('--ac-dock-height', (dock?.offsetHeight || 0) + 'px');
    }
    if (typeof ResizeObserver === 'function') {
        const observer = new ResizeObserver(syncHeights);
        [header, navigation, dock].filter(Boolean).forEach(element => observer.observe(element));
    }
    window.addEventListener('resize', syncHeights);
    syncHeights();

    // Move the original links so keyboard order and spoken order always match the screen.
    const order = drawer.querySelector('.au-order');
    const groups = drawer.querySelector('[data-categories]');
    const numbered = drawer.querySelector('[data-numbers]');
    if (order && groups && numbered) {
        const lists = Array.from(groups.querySelectorAll('ul'), list => [list, Array.from(list.children)]);
        const stops = lists.flatMap(pair => pair[1]).sort((a, b) => Number(a.dataset.stop) - Number(b.dataset.stop));
        const key = 'it-explore-order';
        function arrange(mode) {
            const byNumber = mode === 'number';
            if (byNumber) numbered.replaceChildren(...stops);
            else lists.forEach(([list, items]) => list.replaceChildren(...items));
            numbered.hidden = !byNumber;
            groups.hidden = byNumber;
            for (const button of order.querySelectorAll('button'))
                button.setAttribute('aria-pressed', String(button.dataset.order === (byNumber ? 'number' : 'group')));
            numbered.parentElement.scrollTop = 0;
        }
        order.hidden = false;
        let preference;
        try { preference = localStorage.getItem(key); } catch (_) {}
        arrange(preference);
        order.addEventListener('click', event => {
            const button = event.target.closest('[data-order]');
            if (!button) return;
            arrange(button.dataset.order);
            try { localStorage.setItem(key, button.dataset.order); } catch (_) {}
        });
    }
    document.addEventListener('click', event => {
        if (event.target.closest?.('[data-open-explore]')) toggle.click();
    });
    function updateCurrent() {
        const current = new URL(location.href);
        drawer.querySelectorAll('a[data-nav]').forEach(link => {
            const target = new URL(link.href, current.href);
            const path = target.pathname.replace(/\/$/, '').toLowerCase();
            const active = target.origin === current.origin && current.pathname.replace(/\/$/, '').toLowerCase() === path;
            if (active) link.setAttribute('aria-current', 'page');
            else link.removeAttribute('aria-current');
        });
    }
    function close() {
        if (drawer.open) drawer.close();
        toggle.setAttribute('aria-expanded', 'false');
    }
    toggle.addEventListener('click', () => {
        if (drawer.open) { close(); return; }
        updateCurrent();
        drawer.showModal();
        toggle.setAttribute('aria-expanded', 'true');
    });
    drawer.addEventListener('close', () => toggle.setAttribute('aria-expanded', String(drawer.open)));
    drawer.addEventListener('keydown', event => {
        if (event.key !== 'Tab' || event.altKey || event.ctrlKey || event.metaKey || !drawer.open) return;
        // The order switch moves the links between lists while the drawer is open.
        const items = Array.from(drawer.querySelectorAll('button:enabled, a[href]'))
            .filter(item => item.tabIndex >= 0 && item.getClientRects().length);
        const first = items[0], last = items[items.length - 1];
        const edge = event.shiftKey ? first : last;
        if (edge && document.activeElement === edge) {
            event.preventDefault();
            (event.shiftKey ? last : first).focus();
        }
    });
    drawer.addEventListener('click', event => {
        const target = event.target;
        if (!(target instanceof Element)) return;
        if (target.closest('[data-feature-close]')) { close(); return; }
        if (target === drawer) {
            const bounds = drawer.getBoundingClientRect();
            if (event.clientX < bounds.left || event.clientX > bounds.right || event.clientY < bounds.top || event.clientY > bounds.bottom) close();
            return;
        }
        // Do not cancel the existing data-nav handler; it preserves music playback.
        if (target.closest('a[data-nav]') && event.button === 0 && !event.ctrlKey && !event.metaKey && !event.altKey && !event.shiftKey) close();
    });
    window.addEventListener('it:init-page', updateCurrent);
    window.addEventListener('popstate', () => { close(); updateCurrent(); });
    updateCurrent();
})();

// Page-local controls are discarded with their host. No draft or room data enters storage.
(() => {
    function initializeEdition() {
        const summary = document.querySelector('[data-mix-summary]');
        if (summary && !summary.dataset.ready) {
            const form = summary.closest('form');
            function update() {
                const value = key => form.elements.namedItem('Rule.' + key)?.value?.trim();
                const chosen = [value('Genre'), value('Artist'), value('College')].filter(Boolean);
                if (value('From')) chosen.push('From ' + value('From'));
                if (value('Until')) chosen.push('Through ' + value('Until'));
                if (form.querySelector('input[type=checkbox][name="Rule.Unplayed"]')?.checked) chosen.push('Unplayed');
                summary.textContent = chosen.length ? chosen.join(' · ') : 'All genres, artists and colleges';
                summary.hidden = false;
            }
            summary.dataset.ready = 'true';
            form.addEventListener('input', update);
            update();
        }
        const blind = document.getElementById('itUnheardAudio');
        const sleeve = blind?.closest('.au-blind');
        if (sleeve && !sleeve.dataset.ready) {
            sleeve.dataset.ready = 'true';
            for (const name of ['playing', 'pause', 'waiting', 'seeking', 'ended', 'error']) {
                blind.addEventListener(name, () => sleeve.classList.toggle('au-listening', name === 'playing'));
            }
        }
    }
    window.addEventListener('it:init-page', initializeEdition);
    initializeEdition();
})();
