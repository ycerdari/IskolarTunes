(function () {
    'use strict';

    var scriptSrc = document.currentScript ? document.currentScript.src : '';
    var listener = document.getElementById('itPersistentPlayer')?.dataset.listener || document.body.dataset.listener;
    var scope = listener ? ':' + listener : '';
    var KEY = 'it-prefs' + scope;
    var root = document.documentElement;
    var textPct = 100;

    var css = [
        'html[data-it-hic]{--it-ln:var(--it-tx);--it-mu:var(--it-tx);}',
        'html[data-it-rmot] *,html[data-it-rmot] *::before,html[data-it-rmot] *::after{animation:none!important;transition:none!important;scroll-behavior:auto!important;}',
        'html[data-it-dens="compact"] .it-row{padding-top:6px;padding-bottom:6px;}',
        'html[data-it-dens="compact"] .it-card{padding:20px 24px;}',
        'html[data-it-dens="compact"] .it-shelf-grid{gap:12px;}',
        'html[data-it-dens="compact"] .st-row{padding:10px 0;}',
        'html[data-it-focus] :focus-visible{outline:3px solid var(--it-ac)!important;outline-offset:2px;}',
        'html[data-it-spin="0"] .it-vinyl{animation:none!important;}'
    ].join('\n');

    var style = document.createElement('style');
    style.id = 'it-prefs-css';
    style.textContent = css;
    document.head.appendChild(style);

    function setAttr(name, value) {
        if (value === null) root.removeAttribute(name); else root.setAttribute(name, value);
    }

    var canZoom = !!(window.CSS && CSS.supports && CSS.supports('zoom', '1.5'));

    function fitText() {
        root.style.zoom = '';
        root.style.fontSize = '';
        if (textPct === 100) return;
        if (canZoom) {
            root.style.zoom = String(textPct / 100);
        } else {
            var base = window.innerWidth >= 768 ? 16 : 14;
            root.style.fontSize = (base * textPct / 100) + 'px';
        }
    }
    window.addEventListener('resize', fitText);

    function apply(key, value) {
        switch (key) {
            case 'txt':
                var n = Number(value);
                textPct = (n >= 75 && n <= 200) ? n : 100;
                fitText();
                break;
            case 'dens': setAttr('data-it-dens', value === '1' ? 'compact' : 'comfortable'); break;
            case 'rmot': setAttr('data-it-rmot', value === '1' ? '' : null); break;
            case 'hic': setAttr('data-it-hic', value === '1' ? '' : null); break;
            case 'focus': setAttr('data-it-focus', value === '1' ? '' : null); break;
            case 'spin': setAttr('data-it-spin', value === '0' ? '0' : '1'); break;
        }
    }

    function read() {
        try { return JSON.parse(localStorage.getItem(KEY)) || {}; } catch (e) { return {}; }
    }

    function write(p) {
        try { localStorage.setItem(KEY, JSON.stringify(p)); } catch (e) { }
    }

    function applyAll(p) {
        Object.keys(p).forEach(function (k) { apply(k, String(p[k])); });
    }

    function fire() {
        try { window.dispatchEvent(new Event('it-prefs')); } catch (e) { }
    }

    function set(key, value) {
        var p = read();
        p[key] = value;
        write(p);
        apply(key, value);
        fire();
    }

    function merge(obj) {
        var p = read();
        Object.keys(obj).forEach(function (k) { p[k] = obj[k]; });
        write(p);
        applyAll(obj);
        fire();
    }

    window.itPrefs = { set: set, merge: merge, read: read };
    applyAll(read());

    // Once per browser tab session, fetch the saved preferences so they follow the person across devices.
    function signedIn() {
        return !!document.querySelector('.it-avatar') || !!document.querySelector('.st-shell');
    }

    function sync() {
        if (!scriptSrc || !signedIn()) return;
        try { if (sessionStorage.getItem('it-prefs-synced' + scope)) return; } catch (e) { return; }

        var url = new URL('../settings/prefs', scriptSrc).href;
        fetch(url, { credentials: 'same-origin', redirect: 'manual', headers: { Accept: 'application/json' } })
            .then(function (r) {
                if (window.itCheckSessionExpired && window.itCheckSessionExpired(r)) return null;
                if (!r.ok) throw new Error('not signed in');
                return r.json();
            })
            .then(function (p) {
                if (!p) return;
                try { sessionStorage.setItem('it-prefs-synced' + scope, '1'); } catch (e) { }
                try {
                    if (p.theme !== undefined && !localStorage.getItem('it-theme')) {
                        var t = p.theme === '1' ? 'light' : 'dark';
                        localStorage.setItem('it-theme', t);
                        root.setAttribute('data-bs-theme', t);
                    }
                } catch (e) { }
                delete p.theme;
                merge(p);
            })
            .catch(function () { });
    }

    sync();
})();
