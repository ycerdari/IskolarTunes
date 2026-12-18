// Runs before CSS in every layout. Theme changes never need a page request.
(function () {
    'use strict';
    if (window.itTheme) return;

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
})();
