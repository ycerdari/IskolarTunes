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
    var pendingRead = null;
    var activeRead = null;
    var currentPage = new URL(window.location.href);
    var recovery = document.getElementById('sigRecovery');

    function recover(message, retry, previousFocus) {
        if (!recovery) {
            if (window.itFeedback) window.itFeedback.notify(message, 'error');
            else window.itAnnounceStatus(message);
            return;
        }
        var button = recovery.querySelector('[data-retry]');
        button.hidden = !retry;
        button.onclick = retry || null;
        recovery.querySelector('#sigMessage').textContent = message;
        recovery.querySelector('[data-dismiss]').onclick = function () {
            recovery.hidden = true;
            button.onclick = null;
            if (previousFocus?.isConnected) previousFocus.focus();
            else document.getElementById('mainContent')?.focus();
        };
        recovery.hidden = false;
        recovery.focus();
    }
    var focusable = 'a[href],button:not(:disabled),input:not([type=hidden]),select,textarea,summary';

    function rememberPosition(content) {
        // Store only coordinates and an index. Never put form values in history.
        var focusIndex = Array.from(content.querySelectorAll(focusable)).indexOf(document.activeElement);
        history.replaceState(Object.assign({}, history.state, { appY: window.scrollY, focusIndex }), '', location.href);
    }

    function enterPage(content, target, restore, keepSearch) {
        if (keepSearch) return;
        var fragment;
        if (target.hash) {
            try { fragment = document.getElementById(decodeURIComponent(target.hash.slice(1))); }
            catch (_) { /* Invalid fragments still open the requested page. */ }
        }
        var previous = restore && history.state;
        var row = previous && previous.focusIndex >= 0 && content.querySelectorAll(focusable)[previous.focusIndex];
        var destination = row || fragment || content.querySelector('h1') || document.getElementById('mainContent');
        if (destination && !destination.closest('[hidden], [inert]')) {
            if (!destination.matches(focusable + ',[tabindex]')) destination.tabIndex = -1;
            destination.focus({ preventScroll: true });
        }
        if (previous && Number.isFinite(previous.appY)) window.scrollTo(0, previous.appY);
        else if (fragment) fragment.scrollIntoView({ block: 'start' });
        else window.scrollTo(0, 0);
    }

    // Refresh only the list of eligible songs. The private letter stays in its original form.
    async function searchCapsule(form, url) {
        if (form.hasAttribute('aria-busy')) return;
        var wrap = form.closest('.tc-form-wrap');
        var select = wrap.querySelector('[data-capsule-options]');
        var status = wrap.querySelector('[data-capsule-result]');
        var button = form.querySelector('button[type=submit]');
        form.setAttribute('aria-busy', 'true');
        button.disabled = true;
        status.textContent = 'Finding songs…';
        try {
            var result = await fetch(url.href, {
                credentials: 'same-origin', redirect: 'manual', cache: 'no-store',
                headers: { 'X-Partial': '1', Accept: 'text/html' }
            });
            if (!form.isConnected || window.itCheckSessionExpired?.(result)) return;
            if (!result.ok) throw new Error();
            var html = new DOMParser().parseFromString(await result.text(), 'text/html');
            var options = html.querySelector('[data-capsule-options]');
            if (!options || !form.isConnected) throw new Error();
            if (form.querySelector('[name=q]').value !== url.searchParams.get('q')) {
                status.textContent = 'The search changed. Choose Find again.';
                return;
            }
            var selected = select.value;
            var earlier = select.selectedOptions[0];
            var count = Math.max(0, options.options.length - 1);
            select.replaceChildren(...options.children);
            if (selected && earlier && !Array.from(select.options).some(option => option.value === selected))
                select.append(earlier);
            select.value = selected;
            wrap.querySelector('.tc-form input[name=q]').value = url.searchParams.get('q') || '';
            status.textContent = (count ? count + (count === 1 ? ' matching song.' : ' matching songs.')
                : 'No eligible songs found.') + (selected ? ' Your selection is unchanged.' : '');
            select.focus();
        } catch (_) {
            if (form.isConnected) status.textContent = 'Could not load songs. Your letter is still here. Try Find again.';
        } finally {
            form.removeAttribute('aria-busy');
            button.disabled = false;
        }
    }

    function updateNavigationState() {
        var current = new URL(window.location.href);
        document.querySelectorAll('.it-tabs [data-nav], .it-bottom-nav [data-nav]').forEach(function (link) {
            var target = new URL(link.href, current.href);
            var path = current.pathname.toLowerCase().replace(/\/$/, '') || '/';
            var dest = target.pathname.toLowerCase().replace(/\/$/, '') || '/';
            var active = dest === path || (dest !== '/' && path.startsWith(dest + '/'));
            if (!active && link.hasAttribute('data-library-nav')) {
                var root = dest.slice(0, dest.lastIndexOf('/'));
                active = /^\/(?:playlists|collections\/(?:liked|playlist|recent|most-played|unplayed|following))(?:\/|$)/.test(path.slice(root.length));
            }
            link.classList.toggle('active', active);
            if (active) link.setAttribute('aria-current', 'page');
            else link.removeAttribute('aria-current');
        });
    }

    function loadPageScripts(parsed) {
        return Array.prototype.reduce.call(parsed.querySelectorAll('script[src]'), function (chain, source) {
            return chain.then(function () {
                var src = new URL(source.getAttribute('src'), window.location.href).href;
                var exists = Array.prototype.some.call(document.scripts, function (script) { return script.src === src; });
                if (exists) return;
                return new Promise(function (resolve, reject) {
                    var script = document.createElement('script');
                    script.dataset.partialPage = 'true';
                    script.src = src;
                    script.onload = resolve;
                    script.onerror = function () { script.remove(); reject(new Error('Page script failed to load.')); };
                    document.body.appendChild(script);
                });
            });
        }, Promise.resolve());
    }

    async function navigate(url, options, addHistory, redirectCount) {
        if (navigating) {
            // Never resubmit writes. The latest navigation or search wins after a slow request.
            if (!options || !options.method || options.method === 'GET') {
                pendingRead = [url, options, addHistory, redirectCount];
                activeRead?.abort();
            }
            return;
        }
        var previousFocus = document.activeElement;
        if (recovery) {
            recovery.hidden = true;
            recovery.querySelector('[data-retry]').onclick = null;
        }
        navigating = true;
        var target = new URL(url, window.location.href);
        var requestOptions = Object.assign({
            method: 'GET',
            credentials: 'same-origin',
            redirect: 'manual',
            headers: { 'X-Partial': '1', 'Accept': 'text/html' }
        }, options || {});
        requestOptions.headers = Object.assign({}, requestOptions.headers, { 'X-Partial': '1', 'Accept': 'text/html' });

        if (target.origin !== window.location.origin) {
            navigating = false;
            return;
        }
        var delegated = false;
        // A redirect chain shares its first loading indicator.
        var finishLoading = redirectCount ? null : window.itFeedback?.startLoading();
        try {
            if (requestOptions.method === 'GET' && window.itRead && !requestOptions.signal) {
                activeRead = new AbortController();
                requestOptions.signal = activeRead.signal;
            }
            var response = await (window.itRead || fetch)(target.href, requestOptions);
            activeRead = null;
            if (pendingRead && requestOptions.method === 'GET') return;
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
                delegated = true;
                navigating = false;
                await navigate(destination.href, { method: 'GET', headers: { 'X-Partial': '1', 'Accept': 'text/html' } }, addHistory, (redirectCount || 0) + 1);
                return;
            }
            if (response.status === 409 && requestOptions.method === 'POST') {
                var conflict = document.getElementById('mixConflict');
                var save = document.querySelector('[data-save-mix]');
                if (conflict && save && save.formAction === target.href) {
                    conflict.hidden = false;
                    conflict.focus();
                    return;
                }
            }
            if (!response.ok) throw new Error('Page request failed with status ' + response.status);

            if (response.headers.get('content-type')?.includes('application/json')) {
                var destinationUrl = (await response.json()).data?.location;
                if (!destinationUrl || new URL(destinationUrl, target).origin !== target.origin || redirectCount >= 3)
                    throw new Error('Invalid navigation destination.');
                delegated = true;
                navigating = false;
                await navigate(destinationUrl, { method: 'GET' }, addHistory, (redirectCount || 0) + 1);
                return;
            }
            var parsed = new DOMParser().parseFromString(await response.text(), 'text/html');
            var nextContent = parsed.getElementById('content');
            var content = document.getElementById('content');
            if (!nextContent || !content) { window.location.href = target.href; return; }

            if (pendingRead && requestOptions.method === 'GET') return;
            var keepSearch = addHistory === 'replace' && document.activeElement?.id === 'itSearchInput';
            if (addHistory === true) rememberPosition(content);

            // Detached audio can continue playing after partial navigation; stop blind listening first.
            var blind = document.getElementById('itUnheardAudio');
            if (blind) blind.pause();
            window.dispatchEvent(new Event('it:before-swap'));
            content.replaceChildren.apply(content, Array.from(nextContent.childNodes));
            if (parsed.title) document.title = parsed.title;
            await loadPageScripts(parsed);
            if (addHistory === 'replace') window.history.replaceState({ partial: true }, '', target.href);
            else if (addHistory) window.history.pushState({ partial: true }, '', target.href);
            currentPage = new URL(target.href);
            updateNavigationState();
            window.initPage();
            enterPage(content, target, addHistory === false, keepSearch);
        } catch (error) {
            if (pendingRead && error.name === 'AbortError') return;
            console.error(error);
            var message = 'Could not load this page. Please try again.';
            if (/\/(playlists\/details|collections\/playlist)\/\d+\/?$/i.test(target.pathname)
                && requestOptions.method === 'GET') {
                message = response && [403, 404].includes(response.status)
                    ? 'This playlist is unavailable or you no longer have access.'
                    : 'Could not open the playlist. Check your connection and try again.';
            }
            if (pendingRead && requestOptions.method === 'GET') return;
            // Retry a read only. Never retain or replay a failed POST body.
            if (requestOptions.method === 'GET') {
                var canRetry = !response || response.status >= 500 || response.status === 408
                    || response.status === 429 || response.ok;
                if (!canRetry && response.status === 404 && !/playlist/i.test(target.pathname))
                    message = 'That page is no longer available.';
                recover(message, canRetry ? function () {
                    void navigate(target.href, { method: 'GET' }, addHistory, 0);
                } : null, previousFocus);
            } else {
                recover(response && response.status < 500
                    ? 'This change was not accepted. Check the current details before trying again.'
                    : 'We couldn’t confirm this change. Check the saved version before submitting again.',
                    null, previousFocus);
            }
        } finally {
            finishLoading?.();
            if (!delegated) { navigating = false; activeRead = null; }
            if (!delegated && pendingRead) {
                var later = pendingRead;
                pendingRead = null;
                void navigate(...later);
            }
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
        var submitter = event.submitter;
        var method = (submitter?.getAttribute('formmethod') || form.method || 'get').toUpperCase();
        var url = new URL(submitter?.getAttribute('formaction') || form.action, window.location.href);
        if (url.origin !== window.location.origin) return;
        if (form.dataset?.sigConfirm && window.itFeedback) {
            window.itFeedback.confirmSubmit(event, form.dataset.sigConfirm,
                'This action can’t be undone.', submitter?.textContent.trim() || 'Confirm');
            if (event.defaultPrevented) return;
        }
        event.preventDefault();
        if (navigating && method !== 'GET') {
            window.itAnnounceStatus('Please wait for the current request to finish.');
            return;
        }
        var options = { method: method };
        var fields = new FormData(form);
        // Native FormData(form) excludes the submitter, for example Accept versus Decline.
        if (submitter?.name && !submitter.disabled) fields.append(submitter.name, submitter.value);
        if (method === 'GET') {
            new URLSearchParams(fields).forEach(function (value, key) { url.searchParams.append(key, value); });
        } else {
            options.body = fields;
            options.headers = { 'X-Partial': '1' };
        }
        if (method === 'GET' && form.hasAttribute('data-capsule-search')) {
            void searchCapsule(form, url);
            return;
        }
        var historyMode = form.dataset.navReplace === 'true' ? 'replace' : true;
        delete form.dataset.navReplace;
        if (method === 'GET' || !submitter) {
            void navigate(url.href, options, historyMode, 0);
            return;
        }
        submitter.setAttribute('aria-busy', 'true');
        submitter.disabled = true;
        void navigate(url.href, options, historyMode, 0).finally(function () {
            submitter.disabled = false;
            submitter.removeAttribute('aria-busy');
        });
    });

    window.itNavigate = function (url, options, historyMode) {
        navigate(url, options || { method: 'GET' }, historyMode === undefined ? true : historyMode, 0);
    };

    window.addEventListener('popstate', function () {
        var next = new URL(window.location.href);
        // A native in-page jump (for example Rewind chapters) needs no fetch or form reset.
        if (!navigating && next.pathname === currentPage.pathname && next.search === currentPage.search
            && next.hash !== currentPage.hash) {
            currentPage = next;
            return;
        }
        navigate(next.href, { method: 'GET' }, false, 0);
    });
    window.addEventListener('hashchange', function () { currentPage = new URL(window.location.href); });
    window.initPage = function () {
        window.dispatchEvent(new Event('it:init-page'));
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

    if (typeof MutationObserver === 'function')
        new MutationObserver(refresh).observe(root, { attributes: true, attributeFilter: ['data-bs-theme'] });
    refresh();
})();

// IskolarTunes: load the per-user display preferences (text size, density, accessibility).
(function () {
    var cur = document.currentScript;
    if (window.itPrefs || !cur || !cur.src) return;
    var s = document.createElement('script');
    // Resolve the sibling directly. A versioned site.<hash>.js must never load itself.
    s.src = new URL('prefs.js', cur.src).href;
    s.defer = true;
    document.head.appendChild(s);
})();
