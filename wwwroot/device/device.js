const $ = id => document.getElementById(id);
const audio = document.querySelector('audio');
let items = [], active = -1, object, expiry, version = 0;
function stop() {
    version++;
    clearTimeout(expiry);
    audio.pause();
    audio.removeAttribute('src');
    audio.load();
    if (object) URL.revokeObjectURL(object);
    object = null;
    active = -1;
    $('title').textContent = 'Ready to listen';
    document.querySelectorAll('[aria-current]').forEach(el => el.removeAttribute('aria-current'));
}
async function play(item, button) {
    stop();
    const ticket = version;
    $('message').textContent = '';
    try {
        const source = item.file || (await item.read()).blob;
        if (ticket !== version) return;
        if (!item.file) expiry = setTimeout(() => { stop(); refresh(); }, Math.max(0, item.expires - Date.now()));
        active = items.indexOf(item);
        button.setAttribute('aria-current', 'true');
        $('title').textContent = item.title;
        object = URL.createObjectURL(source);
        audio.src = object;
        await audio.play();
    } catch { if (ticket === version) $('message').textContent = 'Cannot play this song. Check its format or permission.'; }
}
function button(text, handler) {
    const btn = document.createElement('button');
    btn.textContent = text;
    btn.onclick = handler;
    return btn;
}
$('files').onchange = () => {
    for (const file of $('files').files) {
        const row = document.createElement('li');
        const item = { title: file.name, file };
        const btn = button(file.name, () => play(item, btn));
        item.button = btn;
        items.push(item);
        row.append(btn);
        $('queue').append(row);
    }
    $('files').value = '';
};
$('previous').onclick = () => items[Math.max(0, active - 1)]?.button.click();
$('next').onclick = () => items[active + 1]?.button.click();
audio.onended = () => { if (active >= 0) $('next').click(); };
function clearLocal() {
    stop();
    items = [];
    $('files').value = '';
    $('queue').replaceChildren();
}
$('clear').onclick = clearLocal;
async function refresh() {
    if (object && active === -1) stop();
    $('saved').replaceChildren();
    try {
        const songs = await window.itOffline.entries();
        for (const song of songs) {
            const row = document.createElement('li');
            const btn = button(song.title, () => play(song, btn));
            row.append(btn, ' ', button('Remove', async () => { await song.remove(); refresh(); }));
            $('saved').append(row);
        }
        if (!songs.length) $('saved').textContent = 'No available offline saves in this tab.';
        const info = await navigator.storage?.estimate();
        if (info?.quota) $('storage').textContent = Math.floor((info.quota - info.usage) / 1048576) + ' MB available for this site';
    } catch { $('saved').textContent = 'Could not check offline saves. Try again.'; }
}
$('remove').onclick = () => window.itOffline?.lock();
$('refresh').onclick = refresh;
window.addEventListener('online', refresh);
window.addEventListener('it:locked', () => {
    // Hosted reads (including a pending blob) are independent of local files.
    if (active === -1) stop();
    $('saved').replaceChildren();
});
window.addEventListener('pagehide', clearLocal);
window.addEventListener('pageshow', refresh);
window.itOffline?.prepare().then(() => $('ready').textContent = 'This page is ready for offline use. Bookmark it to return.')
    .catch(() => $('ready').textContent = 'Offline startup unavailable. Local files still work.');
