// Keep a normal link as a fallback. Only one preview can be loaded at a time.
(() => {
    const controls = document.createElement('div');
    const audio = document.createElement('audio');
    const close = document.createElement('button');
    const message = document.createElement('span');
    let current;
    audio.controls = true;
    audio.preload = 'none';
    close.type = 'button';
    close.textContent = 'Close preview';
    message.setAttribute('role', 'status');
    controls.append(audio, message, close);

    function stop(focus) {
        if (!current) return;
        audio.pause();
        audio.removeAttribute('src');
        audio.load();
        controls.remove();
        message.textContent = '';
        current.hidden = false;
        if (focus) current.focus();
        current = null;
    }

    document.addEventListener('click', event => {
        const link = event.target.closest('a[data-preview]');
        if (!link || event.defaultPrevented || event.button || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        event.preventDefault();
        stop(false);
        current = link;
        link.hidden = true;
        link.after(controls);
        audio.setAttribute('aria-label', link.getAttribute('aria-label'));
        audio.src = link.href;
        audio.focus();
        audio.play().catch(() => {
            if (current === link && audio.error) message.textContent = 'Preview unavailable. Close and try again.';
        });
    });
    close.addEventListener('click', () => stop(true));
    controls.addEventListener('keydown', e => { if (e.key === 'Escape') stop(true); });
    window.addEventListener('pagehide', () => stop(false));
})();
