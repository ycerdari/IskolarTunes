(() => {
    document.addEventListener('play', event => {
        if (event.target instanceof HTMLAudioElement) {
            document.querySelectorAll('audio').forEach(other => { if (other !== event.target) other.pause(); });
        }
    }, true);
    document.querySelectorAll('[data-delete-confirm]').forEach(form => {
        form.addEventListener('submit', event => {
            if (!window.confirm(form.dataset.deleteConfirm || 'Delete this track?')) {
                event.preventDefault();
            }
        });
    });
})();
