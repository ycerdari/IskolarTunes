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

    const search = document.getElementById('acFindTrack');
    const visibility = document.getElementById('recordStatus');
    if (!search) return;
    // Reuse one set of native controls, moving it to the selected row.
    const preview = new Audio();
    preview.controls = true;
    preview.preload = 'none';
    preview.className = 'it-studio-saved-audio';
    let active;
    function closePreview() {
        if (!active) return;
        preview.pause();
        preview.removeAttribute('src');
        preview.load();
        preview.remove();
        active.hidden = false;
        active = null;
    }
    document.addEventListener('click', event => {
        const button = event.target.closest('[data-preview-url]');
        if (!button) return;
        closePreview();
        active = button;
        active.hidden = true;
        active.after(preview);
        preview.setAttribute('aria-label', active.getAttribute('aria-label'));
        preview.src = active.dataset.previewUrl;
        preview.focus();
        // Native controls remain available when autoplay is denied.
        preview.play().catch(() => {});
    });
    window.addEventListener('pagehide', closePreview);
    const rows = [...document.querySelectorAll('.it-studio-track-row')].map(row => ({
        row,
        text: [...row.querySelectorAll('h2, .it-studio-track-info p, .it-studio-visibility')]
            .map(el => el.textContent).join(' ').toLowerCase()
    }));
    const result = search.parentElement.querySelector('output');
    function filter() {
        const term = search.value.trim().toLowerCase();
        let count = 0;
        for (const { row, text } of rows) {
            row.hidden = !text.includes(term) || Boolean(visibility?.value
                && row.querySelector('[data-status]')?.dataset.status !== visibility.value);
            if (row.hidden && active && row.contains(active)) closePreview();
            if (!row.hidden) count++;
        }
        result.textContent = count ? count + ' of ' + rows.length : 'No matches';
    }
    search.parentElement.hidden = false;
    search.addEventListener('input', filter);
    visibility?.addEventListener('change', filter);
    filter();
})();
