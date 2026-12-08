(function () {
    'use strict';
    const header = document.querySelector('.it-header-persistent');
    const toggle = document.getElementById('itFeaturesToggle');
    const drawer = document.getElementById('itFeatureDrawer');
    if (!header || !toggle || !drawer) return;

    function syncHeaderHeight() {
        document.documentElement.style.setProperty('--it-sticky-header-h', header.offsetHeight + 'px');
    }
    if (typeof ResizeObserver === 'function') new ResizeObserver(syncHeaderHeight).observe(header);
    window.addEventListener('resize', syncHeaderHeight);
    syncHeaderHeight();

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
