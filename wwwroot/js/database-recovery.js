// Explicit opt-in. Native fetch, form posts and the audio element are never intercepted.
(function () {
    'use strict';
    const banner = document.getElementById('itDatabaseRecovery');
    let waiting = 0;
    function busy(delta) {
        waiting += delta;
        if (banner) banner.hidden = waiting === 0;
    }
    function delay(ms, signal) {
        return new Promise((resolve, reject) => {
            function abort() {
                clearTimeout(timer);
                reject(new DOMException('Read cancelled', 'AbortError'));
            }
            const timer = setTimeout(() => {
                signal?.removeEventListener('abort', abort);
                resolve();
            }, ms);
            if (signal?.aborted) abort();
            else signal?.addEventListener('abort', abort, { once: true });
        });
    }

    // Audio errors hide the underlying status. Only treat them as a database
    // outage if our own last-known readiness endpoint confirms it.
    window.itDatabaseUnavailable = async function () {
        const stop = new AbortController();
        const timeout = setTimeout(() => stop.abort(), 3000);
        try {
            const response = await fetch('/health/ready', {
                cache: 'no-store', redirect: 'manual', signal: stop.signal
            });
            if (response.status !== 503) return false;
            const state = await response.json();
            return state.check === 'last-known-readiness' && state.status === 'unavailable';
        } catch { return false; }
        finally { clearTimeout(timeout); }
    };

    window.itRead = async function (input, options = {}) {
        if ((options.method || 'GET').toUpperCase() !== 'GET' || options.body != null ||
            !(typeof input === 'string' || input instanceof URL)) return fetch(input, options);
        const url = new URL(input, document.baseURI);
        if (url.origin !== location.origin) return fetch(input, options);
        const request = { ...options, redirect: 'manual' };
        const deadline = Date.now() + 105000;
        let showing = false;
        try {
            for (let retry = 0; ; retry++) {
                const response = await fetch(url.href, request);
                // The server decides which routes and query parameters can safely repeat.
                if (response.status !== 503 || response.redirected ||
                    response.headers.get('X-IskolarTunes-Recovery') !== 'retry-read' || retry >= 8)
                    return response;
                const seconds = Number(response.headers.get('Retry-After') || 10);
                if (!Number.isFinite(seconds) || seconds < 0) return response;
                const ms = Math.max(1000, seconds * 1000) + Math.floor(Math.random() * 500);
                if (Date.now() + ms > deadline) return response;
                if (!showing) { busy(1); showing = true; }
                await delay(ms, request.signal);
            }
        } finally {
            if (showing) busy(-1);
        }
    };
})();
