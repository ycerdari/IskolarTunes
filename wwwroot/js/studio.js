(() => {
    document.addEventListener('play', event => {
        if (event.target instanceof HTMLAudioElement) {
            document.querySelectorAll('audio').forEach(other => { if (other !== event.target) other.pause(); });
        }
    }, true);
    document.querySelectorAll('[data-delete-confirm]').forEach(form => {
        form.addEventListener('submit', event => {
            const text = form.dataset.deleteConfirm || 'This cannot be undone.';
            if (window.itFeedback) window.itFeedback.confirmSubmit(event, 'Delete track?', text, 'Delete track');
            else if (!window.confirm(text)) event.preventDefault();
        });
    });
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
            if (event.key === 'Escape' && compact.matches && !links.hidden) {
                showLinks(false);
                menu.focus();
            }
        });
        compact.addEventListener('change', resize);
        resize();
    }

    const search = document.getElementById('acFindTrack');
    if (!search) return;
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
            row.hidden = !text.includes(term);
            if (!row.hidden) count++;
        }
        result.textContent = count ? count + ' of ' + rows.length : 'No matches';
    }
    search.parentElement.hidden = false;
    search.addEventListener('input', filter);
    filter();
})();
