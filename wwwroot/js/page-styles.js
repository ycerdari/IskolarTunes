(() => {
    'use strict';
    if (window.itPageStyles) return;

    // Keep optional web fonts off the render-critical path. Capture also sees
    // failures on the first document before the navigation script is loaded.
    document.addEventListener('load', ({ target }) => {
        if (target.matches?.('link[data-optional-font]')) target.media = 'all';
    }, true);

    function retry(link) {
        const url = new URL(link.href);
        url.searchParams.set('styleRetry', '1');
        link.href = url.href;
    }

    document.addEventListener('error', ({ target }) => {
        if (!target.matches?.('link[rel="stylesheet"]') || target.dataset.staging) return;
        const url = new URL(target.href);
        if (url.origin === location.origin && !url.searchParams.has('styleRetry')) retry(target);
    }, true);

    function ready(link, signal) {
        return new Promise((resolve, reject) => {
            function finish(error) {
                clearTimeout(timer);
                signal?.removeEventListener('abort', cancel);
                link.onload = link.onerror = null;
                if (error) reject(error);
                else resolve();
            }
            const cancel = () => finish(new DOMException('Navigation cancelled', 'AbortError'));
            const timer = setTimeout(() => finish(new Error('Page style timed out')), 10000);
            if (signal?.aborted) return cancel();
            signal?.addEventListener('abort', cancel, { once: true });
            link.onload = () => finish();
            link.onerror = () => {
                if (new URL(link.href).searchParams.has('styleRetry')) finish(new Error('Page style unavailable'));
                else retry(link);
            };
            document.head.append(link);
        });
    }

    // Stage destination styles with inactive media. The old page remains intact
    // until the request wins, including when a slow stylesheet fails twice.
    window.itPageStyles = async (parsed, signal) => {
        const previous = [...document.querySelectorAll('link[data-page-style], #content link[rel="stylesheet"]')];
        const next = new Map();
        const staged = [];
        const waiting = [];
        try {
            for (const source of parsed.querySelectorAll('link[data-page-style], #content link[rel="stylesheet"]')) {
                const url = new URL(source.getAttribute('href'), document.baseURI);
                if (url.origin !== location.origin) throw new Error('Unexpected page stylesheet');
                source.remove();
                if (next.has(url.href)) continue;
                const slot = source.dataset.pageStyle || 'view';
                let link = previous.find(item => item.href === url.href && item.sheet);
                if (!link) {
                    link = document.createElement('link');
                    link.rel = 'stylesheet';
                    link.media = 'print';
                    link.href = url.href;
                    link.dataset.staging = 'true';
                    staged.push(link);
                    waiting.push(ready(link, signal));
                }
                next.set(url.href, { link, slot });
            }
            await Promise.all(waiting);
        } catch (error) {
            staged.forEach(link => link.remove());
            throw error;
        }
        return commit => {
            if (!commit) return staged.forEach(link => link.remove());
            const keep = new Set();
            for (const { link, slot } of next.values()) {
                keep.add(link);
                delete link.dataset.staging;
                link.dataset.pageStyle = slot;
                const anchor = document.querySelector('meta[data-style-anchor="' + slot + '"]');
                if (anchor) anchor.before(link);
                else document.head.append(link);
                link.media = 'all';
            }
            previous.forEach(link => { if (!keep.has(link)) link.remove(); });
        };
    };
})();
