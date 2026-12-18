(() => {
    document.addEventListener('play', event => {
        if (event.target instanceof HTMLAudioElement) {
            document.querySelectorAll('audio').forEach(other => { if (other !== event.target) other.pause(); });
        }
    }, true);
})();

(() => {
    const menu = document.getElementById('acStudioMenu');
    if (menu) {
        const links = document.getElementById('acStudioLinks');
        const compact = matchMedia('(max-width: 900px)');
        function showLinks(open) {
            links.hidden = !open;
            menu.setAttribute('aria-expanded', String(open));
            menu.textContent = open ? 'Close' : 'Menu';
        }
        function resize() {
            menu.hidden = !compact.matches;
            showLinks(!compact.matches);
        }
        menu.addEventListener('click', () => showLinks(links.hidden));
        menu.closest('aside').addEventListener('keydown', event => {
            if (!event.defaultPrevented && event.key === 'Escape' && compact.matches && !links.hidden) {
                showLinks(false);
                menu.focus();
            }
        });
        compact.addEventListener('change', resize);
        resize();
    }

    const openMenus = '[data-studio-menu][open]';
    document.addEventListener('click', event => {
        document.querySelectorAll(openMenus).forEach(current => {
            if (!current.contains(event.target)) current.open = false;
        });
    });
    document.addEventListener('keydown', event => {
        const current = event.target.closest?.(openMenus);
        if (event.key === 'Escape' && current) {
            event.preventDefault();
            current.open = false;
            current.querySelector('summary').focus();
        }
    }, true);
    document.addEventListener('toggle', event => {
        if (event.target.matches?.(openMenus)) {
            document.querySelectorAll(openMenus).forEach(current => {
                if (event.target !== current) current.open = false;
            });
        }
    }, true);

    // My tracks and Browse preview use the same player. Keep a link for no-JS access.
    const buttons = document.querySelectorAll('[data-preview-url]');
    if (!buttons.length) return;
    const player = document.createElement('div');
    player.className = 'records-player';
    const audio = new Audio();
    audio.controls = true;
    audio.preload = 'none';
    const close = document.createElement('button');
    close.className = 'records-clear';
    close.type = 'button';
    close.textContent = 'Close preview';
    const error = document.createElement('span');
    error.setAttribute('role', 'status');
    player.append(audio, close, error);
    let active;
    function closePreview(restoreFocus = false) {
        if (!active) return;
        const button = active;
        active = null;
        audio.pause();
        audio.removeAttribute('src');
        audio.load();
        player.remove();
        button.hidden = false;
        if (restoreFocus) button.focus();
    }
    close.addEventListener('click', () => closePreview(true));
    player.addEventListener('keydown', event => {
        if (event.key === 'Escape') closePreview(true);
    });
    audio.addEventListener('error', () => {
        if (active && audio.error) error.textContent = 'Preview unavailable. Close and try again.';
    });
    for (const button of buttons) {
        button.hidden = false;
        button.parentElement.querySelector('[data-preview-fallback]').hidden = true;
        button.addEventListener('click', () => {
            closePreview();
            active = button;
            active.hidden = true;
            error.textContent = '';
            button.after(player);
            audio.setAttribute('aria-label', button.getAttribute('aria-label'));
            audio.src = button.dataset.previewUrl;
            audio.focus();
            // Native controls remain available when autoplay is denied.
            audio.play().catch(() => {});
        });
    }
    window.addEventListener('pagehide', () => closePreview());
})();
