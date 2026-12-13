(function () {
    'use strict';
    const prefix = 'it-saves-';
    const marker = 'it-offline-listener';
    const script = document.currentScript.src;
    const url = id => new URL('../playback/offline/' + id, script).href;
    const root = document.getElementById('itPersistentPlayer');
    const enabled = window.isSecureContext && 'caches' in window && 'serviceWorker' in navigator && !!crypto.subtle;
    const reset = () => {
        sessionStorage.removeItem('it-offline-key');
        sessionStorage.removeItem(marker);
        window.dispatchEvent(new Event('it:locked'));
    };
    function lock() {
        localStorage.removeItem(marker);
        reset();
        if (enabled) caches.keys().then(keys => keys.filter(k => k.startsWith(prefix)).forEach(k => caches.delete(k)));
    }
    window.addEventListener('storage', e => {
        if (e.key === marker && e.newValue !== sessionStorage.getItem(marker)) reset();
    });
    document.addEventListener('submit', e => {
        const path = e.target.action?.toLowerCase();
        if (path?.includes('/account/logout') || path?.includes('/settings/signout-everywhere')) lock();
    });
    try {
        if (root || document.body.dataset.listener) {
            const listener = root?.dataset.listener || document.body.dataset.listener;
            if (listener === 'guest' || localStorage.getItem(marker) !== listener) lock();
            if (listener !== 'guest') {
                localStorage.setItem(marker, listener);
                sessionStorage.setItem(marker, listener);
            }
        }
        if (sessionStorage.getItem(marker) !== localStorage.getItem(marker)) reset();
    } catch { return; }

    async function session(create) {
        const owner = sessionStorage.getItem(marker);
        if (!enabled || !owner || localStorage.getItem(marker) !== owner) return null;
        let raw = sessionStorage.getItem('it-offline-key');
        if (!raw && create) {
            raw = JSON.stringify([...crypto.getRandomValues(new Uint8Array(32))]);
            sessionStorage.setItem('it-offline-key', raw);
        }
        if (!raw) return null;
        const bytes = new Uint8Array(JSON.parse(raw));
        const key = await crypto.subtle.importKey('raw', bytes, 'AES-GCM', false, ['encrypt', 'decrypt']);
        const hash = new Uint8Array(await crypto.subtle.digest('SHA-256', bytes));
        const name = prefix + [...hash].join('-');
        return { key, name, cache: await caches.open(name), valid: () => sessionStorage.getItem('it-offline-key') === raw
            && localStorage.getItem(marker) === owner };
    }
    async function permission(id) {
        const res = await fetch(url(id), { redirect: 'manual', cache: 'no-store' });
        if ((window.itCheckSessionExpired ? window.itCheckSessionExpired(res) : false) || res.type === 'opaqueredirect' || res.status === 401) {
            lock();
            return null;
        }
        if (res.status === 404 || res.status === 403) return null;
        if (!res.ok) throw Error('Permission check failed. Please retry.');
        const { data } = await res.json();
        if (data.owner !== sessionStorage.getItem(marker)) { lock(); return null; }
        return data;
    }
    async function prepare() {
        if (!enabled) throw Error('Offline startup requires HTTPS and browser storage.');
        const registration = await navigator.serviceWorker.register(new URL('sw.js', script));
        const worker = registration.active || registration.installing || registration.waiting;
        if (worker && worker.state !== 'activated') await new Promise((resolve, reject) => {
            worker.addEventListener('statechange', () => {
                if (worker.state === 'activated') resolve();
                if (worker.state === 'redundant') reject(Error('Offline setup failed.'));
            });
        });
        // Drop abandoned encrypted caches once the maximum lease has elapsed.
        for (const name of await caches.keys()) {
            if (!name.startsWith(prefix)) continue;
            const cache = await caches.open(name);
            for (const item of await cache.keys()) {
                const response = await cache.match(item);
                if (Number(response?.headers.get('expires-ms') || 0) <= Date.now()) await cache.delete(item);
            }
        }
    }
    function params(iv, meta) {
        return { name: 'AES-GCM', iv, additionalData: new TextEncoder().encode(JSON.stringify(meta)) };
    }
    async function save(id, progress) {
        await prepare();
        const grant = await permission(id);
        if (!grant) throw Error('Offline permission is unavailable.');
        const store = await session(true);
        if (!store) throw Error('Enable browser storage first.');
        const response = await fetch(grant.audio, { redirect: 'manual', cache: 'no-store' });
        if (window.itCheckSessionExpired(response) || !response.ok) throw Error('Download failed. Try again.');
        const reader = response.body.getReader();
        const chunks = [];
        let length = 0;
        while (true) {
            const { done, value } = await reader.read();
            if (done) break;
            chunks.push(value);
            length += value.length;
            if (length > 32 * 1024 * 1024) { await reader.cancel(); throw Error('Song exceeds the offline size limit.'); }
            progress((length / 1048576).toFixed(1) + ' MB');
        }
        if (!length || (await permission(id))?.revision !== grant.revision) throw Error('Song changed. Try again.');
        const iv = crypto.getRandomValues(new Uint8Array(12));
        const meta = { id, revision: grant.revision, expires: Date.now() + 86400000, type: response.headers.get('Content-Type') };
        const payload = new Blob([JSON.stringify(grant.title), '\n', ...chunks]);
        const encrypted = await crypto.subtle.encrypt(params(iv, meta), store.key, await payload.arrayBuffer());
        if (!store.valid()) throw Error('Session changed.');
        await store.cache.put(url(id), new Response(encrypted, { headers: {
            'expires-ms': String(meta.expires), 'it-meta': JSON.stringify(meta), 'it-iv': JSON.stringify([...iv])
        } }));
    }
    async function entries() {
        const store = await session(false);
        if (!store) return [];
        const result = [];
        for (const item of await store.cache.keys()) {
            const response = await store.cache.match(item);
            const meta = JSON.parse(response.headers.get('it-meta'));
            const remove = () => store.cache.delete(item);
            if (meta.expires <= Date.now() || (navigator.onLine && (await permission(meta.id))?.revision !== meta.revision)) {
                await remove();
                continue;
            }
            async function read() {
                if (!store.valid() || meta.expires <= Date.now()) throw Error('Offline copy locked or expired.');
                const iv = new Uint8Array(JSON.parse(response.headers.get('it-iv')));
                const bytes = new Uint8Array(await crypto.subtle.decrypt(params(iv, meta), store.key, await response.clone().arrayBuffer()));
                const index = bytes.indexOf(10);
                return { title: JSON.parse(new TextDecoder().decode(bytes.slice(0, index))),
                    blob: new Blob([bytes.slice(index + 1)], { type: meta.type }) };
            }
            result.push({ title: (await read()).title, remove, read, expires: meta.expires });
        }
        return store.valid() ? result : [];
    }
    window.itOffline = { permission, save, entries, prepare, lock, enabled };
})();
