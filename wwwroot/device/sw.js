// A deliberately narrow scope. Only the anonymous device page and its assets may be cached.
const name = 'it-device-v1';
const files = ['index.html', 'device.js', 'storage.js', 'device.css']
    .map(file => new URL(file, self.registration.scope).href);
self.addEventListener('install', e => e.waitUntil(caches.open(name).then(cache => cache.addAll(files))));
self.addEventListener('activate', e => e.waitUntil((async () => {
    for (const key of await caches.keys()) {
        if (key.startsWith('it-device-v') && key !== name) await caches.delete(key);
    }
    await self.clients.claim();
})()));
self.addEventListener('fetch', event => {
    if (event.request.method !== 'GET' || !files.includes(event.request.url)) return;
    event.respondWith((async () => {
        try {
            const response = await fetch(event.request);
            if (response.ok && !response.redirected) return response;
        } catch { /* Offline. */ }
        return (await caches.open(name)).match(event.request);
    })());
});
