(() => {
    'use strict';
    if (window.itPageStyles) return;

    // Keep optional web fonts off the render-critical path. Capture also sees
    // failures on the first document before the navigation script is loaded.
    const scheduled = new WeakMap();
    document.addEventListener('load', ({ target }) => {
        // A failed HTTP response can still leave link.sheet populated in Chromium.
        scheduled.delete(target);
        if (target.matches?.('link[data-optional-font]')) target.media = 'all';
    }, true);

    function retry(link, attempt = 1) {
        const url = new URL(link.href);
        url.searchParams.set('styleRetry', String(attempt));
        link.href = url.href;
    }

    // Retry document styles in place. Staged links have their own navigation deadline below.
    document.addEventListener('error', ({ target }) => {
        if (!target.matches?.('link[rel="stylesheet"]') || target.dataset.staging || !target.href) return;
        const href = target.href;
        const url = new URL(href);
        if (url.origin !== location.origin || scheduled.get(target) === href) return;
        const previous = url.searchParams.get('styleRetry');
        if (previous !== null && previous !== '1') return;
        scheduled.set(target, href);
        setTimeout(() => {
            if (scheduled.get(target) !== href) return;
            scheduled.delete(target);
            if (!target.isConnected || target.href !== href || target.dataset.staging) return;
            retry(target, previous ? 2 : 1);
        }, (previous ? 1200 : 300) + Math.random() * 200);
    }, true);

    function ready(link, signal, anchor) {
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
            if (anchor) anchor.before(link);
            else document.head.append(link);
        });
    }

    // Stage destination styles with inactive media. The old page remains intact
    // until the request wins, including when a slow stylesheet fails twice.
    window.itPageStyles = async (parsed, signal) => {
        const previous = [...document.querySelectorAll('link[data-page-style], #content link[rel="stylesheet"]')];
        const next = new Map();
        const staged = [];
        const waiting = [];
        let lastReused = -1;
        try {
            for (const source of parsed.querySelectorAll('link[data-page-style], #content link[rel="stylesheet"]')) {
                const url = new URL(source.getAttribute('href'), document.baseURI);
                if (url.origin !== location.origin) throw new Error('Unexpected page stylesheet');
                source.remove();
                if (next.has(url.href)) continue;
                const slot = source.dataset.pageStyle || 'view';
                // Reuse only sheets already in the right slot and relative order.
                const index = previous.findIndex((item, i) => i > lastReused && item.href === url.href
                    && item.parentNode === document.head && item.dataset.pageStyle === slot
                    && item.sheet && !scheduled.has(item));
                let link = previous[index];
                if (link) lastReused = index;
                else {
                    link = document.createElement('link');
                    link.rel = 'stylesheet';
                    link.media = 'print';
                    link.href = url.href;
                    link.dataset.staging = 'true';
                    staged.push(link);
                }
                next.set(url.href, { link, slot });
            }
            // Insert before the next sheet in each slot, so activation never moves a
            // loaded link (which can refetch uncached CSS after the page has changed).
            const anchors = new Map();
            for (const { link, slot } of [...next.values()].reverse()) {
                if (link.dataset.staging) {
                    const anchor = anchors.get(slot) || document.querySelector('meta[data-style-anchor="' + slot + '"]');
                    waiting.push(ready(link, signal, anchor));
                }
                anchors.set(slot, link);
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
                if (!link.dataset.staging) continue;
                delete link.dataset.staging;
                link.dataset.pageStyle = slot;
                // Changing the link's media attribute can start another network request.
                if (link.sheet?.media) link.sheet.media.mediaText = 'all';
                else link.media = 'all';
            }
            previous.forEach(link => { if (!keep.has(link)) link.remove(); });
        };
    };
})();
