// Runs before CSS in every layout. Theme changes never need a page request.
(function () {
    'use strict';
    if (window.itTheme) return;

    var root = document.documentElement;
    var key = 'it-theme';
    var defaultTheme = root.dataset.defaultTheme === 'light' ? 'light' : 'dark';
    var button;

    function valid(value) {
        return value === 'dark' || value === 'light';
    }

    function read() {
        try {
            var value = localStorage.getItem(key);
            return valid(value) ? value : null;
        } catch (_) { return null; }
    }

    function refresh() {
        if (!button) return;
        var label = root.dataset.bsTheme === 'dark' ? 'Switch to light mode' : 'Switch to dark mode';
        button.setAttribute('aria-label', label);
        button.title = label;
    }

    function apply(value) {
        if (!valid(value) || root.dataset.bsTheme === value) return;
        root.dataset.bsTheme = value;
        refresh();
        window.dispatchEvent(new Event('it:theme-changed'));
    }

    function set(value) {
        if (!valid(value)) return;
        apply(value);
        try { localStorage.setItem(key, value); } catch (_) { /* Keep the current page usable. */ }
    }

    window.itTheme = { set: set, read: read };
    if (root.dataset.settingsReset === '1') set(defaultTheme);
    else apply(read() || defaultTheme);

    function bind() {
        button = document.getElementById('themeToggle');
        if (!button) return;
        refresh();
        button.addEventListener('click', function (event) {
            event.preventDefault();
            set(root.dataset.bsTheme === 'dark' ? 'light' : 'dark');
        });
    }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', bind, { once: true });
    else bind();

    window.addEventListener('storage', function (event) {
        if (event.key === key || event.key === null) apply(read() || defaultTheme);
    });
    window.addEventListener('pageshow', function (event) {
        if (event.persisted) apply(read());
    });

    // Match tab artwork to the browser background, independent of the page theme.
    // Use the existing Razor URL so installations under a subpath work as well.
    var icon = document.querySelector?.('link[rel="icon"][sizes="any"]');
    if (icon) {
        var darkIcon = icon.cloneNode(false);
        darkIcon.href = new URL('favicon-dark.ico?v=dinig-1', icon.href).href;
        darkIcon.media = '(prefers-color-scheme: dark)';
        document.querySelectorAll('link[rel="icon"], link[rel="apple-touch-icon"]').forEach(function (link) {
            var url = new URL(link.href);
            url.searchParams.set('v', 'dinig-1');
            link.href = url.href;
            if (link.rel === 'icon') link.media = '(prefers-color-scheme: light)';
        });
        document.head.appendChild(darkIcon);
    }
})();
