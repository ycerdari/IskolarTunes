(() => {
    const button = document.getElementById('itOfflineSave');
    const player = window.itPlayer;
    const offline = window.itOffline;
    if (!button || !player || !offline?.enabled) return;
    const panel = document.getElementById('itExpanded');
    let current, version = 0;
    async function check() {
        const id = player.getCurrentTrack()?.id;
        if (!panel.open || !id || player.isPrivate()) {
            version++;
            current = null;
            button.hidden = true;
            return;
        }
        if (id === current) return;
        const request = ++version;
        current = id;
        button.hidden = true;
        try {
            const grant = await offline.permission(id);
            if (request === version && current === id && panel.open && !player.isPrivate())
                button.hidden = !grant;
        } catch { /* Streaming stays available. */ }
    }
    panel.addEventListener('toggle', () => { current = null; check(); });
    window.addEventListener('player:changed', check);
    window.addEventListener('it-prefs', () => { current = null; check(); });
    button.onclick = async () => {
        if (player.isPrivate() || button.hidden || !current || current !== player.getCurrentTrack()?.id) return;
        button.disabled = true;
        const id = current;
        try {
            await offline.save(id, size => button.textContent = 'Saving ' + size);
            player.notice('Saved for up to 24 hours. Open On this device in Library.');
        } catch (e) {
            player.notice(e.name === 'QuotaExceededError' ? 'Storage full. Remove an offline song and retry.' : 'Unable to save. Check your connection and retry.');
        } finally {
            button.disabled = false;
            button.textContent = 'Save offline';
        }
    };
})();
