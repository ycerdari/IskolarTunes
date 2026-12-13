window.itAnnounceStatus = function (message) {
    var status = document.getElementById('itRequestStatus');
    if (!status) {
        status = document.createElement('div');
        status.id = 'itRequestStatus';
        status.className = 'visually-hidden';
        status.setAttribute('role', 'status');
        status.setAttribute('aria-live', 'polite');
        document.body.appendChild(status);
    }
    status.textContent = '';
    window.setTimeout(function () { status.textContent = message; }, 0);
};

(function () {
    var navigating = false;

    function updateNavigationState() {
        var current = new URL(window.location.href);
        document.querySelectorAll('.it-tabs [data-nav], .it-bottom-nav [data-nav]').forEach(function (link) {
            var target = new URL(link.href, current.href);
            var active = target.pathname === current.pathname
                || (target.pathname !== '/' && current.pathname.indexOf(target.pathname + '/') === 0);
            link.classList.toggle('active', active);
            if (active) link.setAttribute('aria-current', 'page');
            else link.removeAttribute('aria-current');
        });
    }

    function setFavoriteCount(count) {
        var link = document.getElementById('itLibraryLink');
        if (link && Number.isInteger(count) && count >= 0) link.textContent = count > 0 ? 'Library (' + count + ')' : 'Library';
    }

    async function refreshFavoriteCount() {
        var link = document.getElementById('itLibraryLink');
        var url = link && link.getAttribute('data-favorite-count-url');
        if (!url) return;
        try {
            var response = await fetch(url, { credentials: 'same-origin', redirect: 'manual', headers: { Accept: 'application/json' } });
            if (window.itCheckSessionExpired && window.itCheckSessionExpired(response)) return;
            if (!response.ok) throw new Error('Favorite count request failed with status ' + response.status);
            var body = await response.json();
            var data = body && (body.data || body);
            if (!data || !Number.isInteger(data.count) || data.count < 0) throw new Error('Favorite count response was invalid.');
            setFavoriteCount(data.count);
        } catch (error) {
            console.error(error);
            window.itAnnounceStatus('Could not refresh the Library count.');
        }
    }

    window.addEventListener('favorite:changed', function (event) {
        var detail = event.detail || {};
        if (Number.isInteger(detail.favoriteCount)) setFavoriteCount(detail.favoriteCount);
    });

    function loadPageScripts(parsed) {
        return Array.prototype.reduce.call(parsed.querySelectorAll('script[src]'), function (chain, source) {
            return chain.then(function () {
                var src = new URL(source.getAttribute('src'), window.location.href).href;
                var exists = Array.prototype.some.call(document.scripts, function (script) { return script.src === src; });
                if (exists) return;
                return new Promise(function (resolve, reject) {
                    var script = document.createElement('script');
                    script.src = src;
                    script.onload = resolve;
                    script.onerror = reject;
                    document.body.appendChild(script);
                });
            });
        }, Promise.resolve());
    }

    async function navigate(url, options, addHistory, redirectCount) {
        if (navigating) return;
        navigating = true;
        var target = new URL(url, window.location.href);
        var requestOptions = Object.assign({
            credentials: 'same-origin',
            redirect: 'manual',
            headers: { 'X-Partial': '1', 'Accept': 'text/html' }
        }, options || {});
        requestOptions.headers = Object.assign({}, requestOptions.headers, { 'X-Partial': '1', 'Accept': 'text/html' });

        // A redirect chain shares its first loading indicator.
        var finishLoading = redirectCount ? null : window.itFeedback?.startLoading();
        try {
            var response = await fetch(target.href, requestOptions);
            if (window.itCheckSessionExpired && window.itCheckSessionExpired(response)) {
                window.location.href = target.href;
                return;
            }
            if (response.type === 'opaqueredirect') {
                window.location.href = target.href;
                return;
            }
            if (response.status >= 300 && response.status < 400) {
                var location = response.headers.get('Location');
                if (!location) { window.location.href = target.href; return; }
                var destination = new URL(location, target.href);
                if (destination.origin !== window.location.origin || /\/(Identity\/)?Account\/Login\/?$/i.test(destination.pathname)) {
                    window.location.href = destination.href;
                    return;
                }
                if ((redirectCount || 0) >= 3) throw new Error('Too many partial-navigation redirects.');
                navigating = false;
                await navigate(destination.href, { method: 'GET', headers: { 'X-Partial': '1', 'Accept': 'text/html' } }, addHistory, (redirectCount || 0) + 1);
                return;
            }
            if (!response.ok) throw new Error('Page request failed with status ' + response.status);

            if (response.headers.get('content-type')?.includes('application/json')) {
                var destinationUrl = (await response.json()).data?.location;
                if (!destinationUrl || new URL(destinationUrl, target).origin !== target.origin || redirectCount >= 3)
                    throw new Error('Invalid navigation destination.');
                navigating = false;
                await navigate(destinationUrl, { method: 'GET' }, addHistory, (redirectCount || 0) + 1);
                return;
            }
            var parsed = new DOMParser().parseFromString(await response.text(), 'text/html');
            var nextContent = parsed.getElementById('content');
            var content = document.getElementById('content');
            if (!nextContent || !content) { window.location.href = target.href; return; }

            // Detached audio can continue playing after partial navigation; stop blind listening first.
            var blind = document.getElementById('itUnheardAudio');
            if (blind) blind.pause();
            content.replaceChildren.apply(content, Array.from(nextContent.childNodes));
            if (parsed.title) document.title = parsed.title;
            await loadPageScripts(parsed);
            if (addHistory === 'replace') window.history.replaceState({ partial: true }, '', target.href);
            else if (addHistory) window.history.pushState({ partial: true }, '', target.href);
            updateNavigationState();
            window.initPage();
            if (target.hash) document.getElementById(decodeURIComponent(target.hash.slice(1)))?.scrollIntoView();
            else window.scrollTo(0, 0);
        } catch (error) {
            console.error(error);
            var message = 'Could not load this page. Please try again.';
            if (window.itFeedback) window.itFeedback.notify(message, 'error');
            else window.itAnnounceStatus(message);
        } finally {
            finishLoading?.();
            navigating = false;
        }
    }

    document.addEventListener('click', function (event) {
        var target = event.target instanceof Element ? event.target : null;
        var link = target && target.closest('a[data-nav]');
        if (!link || event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || link.target || link.hasAttribute('download')) return;
        var url = new URL(link.href, window.location.href);
        if (url.origin !== window.location.origin) return;
        event.preventDefault();
        navigate(url.href, { method: 'GET' }, true, 0);
    });

    // Feature-level validation runs on the document before this window handler.
    window.addEventListener('submit', function (event) {
        var form = event.target;
        if (event.defaultPrevented || !(form instanceof HTMLFormElement)) return;
        var playingSearch = form.id === 'itSearchForm' && window.itPlayer?.isPlaying();
        if (!form.matches('form[data-nav]') && !playingSearch) return;
        event.preventDefault();
        var method = (form.method || 'get').toUpperCase();
        var submitter = event.submitter;
        var url = new URL(submitter?.getAttribute('formaction') || form.action, window.location.href);
        if (url.origin !== window.location.origin) return;
        var options = { method: method };
        if (method === 'GET') {
            new URLSearchParams(new FormData(form)).forEach(function (value, key) { url.searchParams.append(key, value); });
        } else {
            options.body = new FormData(form);
            options.headers = { 'X-Partial': '1' };
        }
        var historyMode = form.dataset.navReplace === 'true' ? 'replace' : true;
        delete form.dataset.navReplace;
        navigate(url.href, options, historyMode, 0);
    });

    window.itNavigate = function (url, options, historyMode) {
        navigate(url, options || { method: 'GET' }, historyMode === undefined ? true : historyMode, 0);
    };

    window.addEventListener('popstate', function () { navigate(window.location.href, { method: 'GET' }, false, 0); });
    window.initPage = function () {
        window.dispatchEvent(new Event('it:init-page'));
        refreshFavoriteCount();
    };

    window.initPage();
})();

// ===== Theme toggle =====
(function () {
    var root = document.documentElement;
    var btn = document.getElementById('themeToggle');
    if (!btn) return;

    function refresh() {
        var dark = root.getAttribute('data-bs-theme') === 'dark';
        var label = dark ? 'Switch to light mode' : 'Switch to dark mode';
        btn.setAttribute('aria-label', label);
        btn.setAttribute('title', label);
    }

    btn.addEventListener('click', function () {
        var next = root.getAttribute('data-bs-theme') === 'dark' ? 'light' : 'dark';
        root.setAttribute('data-bs-theme', next);
        try { localStorage.setItem('it-theme', next); } catch (e) { }
        refresh();
    });

    refresh();
})();

// IskolarTunes: load the per-user display preferences (text size, density, accessibility).
(function () {
    var cur = document.currentScript;
    if (!cur || !cur.src) return;
    var s = document.createElement('script');
    s.src = cur.src.replace(/site\.js.*$/, 'prefs.js');
    s.defer = true;
    document.head.appendChild(s);
})();
