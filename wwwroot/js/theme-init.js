// Runs before CSS in every layout. Theme changes never need a page request.
(function () {
    'use strict';
    if (window.itTheme) return;

    // Register before the layouts' stylesheet links. Resource errors do not bubble.
    // Retry in place to preserve cascade order, form input and current playback.
    var retries = new WeakMap();
    window.addEventListener('error', function (event) {
        var link = event.target;
        if (!(link instanceof HTMLLinkElement) || link.rel !== 'stylesheet' || !link.href) return;
        var url = new URL(link.href);
        var attempt = retries.get(link) || 0;
        if (url.origin !== window.location.origin || attempt >= 2) return;
        retries.set(link, attempt + 1);
        var original = link.href;
        window.setTimeout(function () {
            if (!link.isConnected || link.href !== original || link.sheet) return;
            url.searchParams.set('it-css-retry', String(attempt + 1));
            link.href = url.href;
        }, (attempt ? 1200 : 300) + Math.random() * 200);
    }, true);

    var root = document.documentElement;
    var key = 'it-theme';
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
    apply(read() || 'dark');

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
        if (event.key === key || event.key === null) apply(read() || 'dark');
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
