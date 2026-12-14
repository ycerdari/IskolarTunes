(function () {
    document.addEventListener('change', function (event) {
        var select = event.target;
        if (!(select instanceof HTMLSelectElement)) return;

        var form = select.closest('form[data-library-auto-submit]');
        if (form) form.requestSubmit();
    });

    document.addEventListener('click', function (event) {
        var target = event.target instanceof Element ? event.target : null;
        if (!target) return;

        var opener = target.closest('[data-library-dialog]');
        if (opener) {
            var dialog = document.getElementById(opener.getAttribute('data-library-dialog'));
            if (!(dialog instanceof HTMLDialogElement)) return;

            dialog.showModal();
            dialog.querySelector('[data-library-name]')?.focus();
            return;
        }

        var closer = target.closest('[data-library-close]');
        var ownerDialog = closer && closer.closest('dialog');
        if (ownerDialog instanceof HTMLDialogElement) ownerDialog.close();
    });

    document.addEventListener('input', function (event) {
        var input = event.target;
        if (!(input instanceof HTMLInputElement) || !input.matches('[data-library-name]')) return;

        var form = input.closest('[data-library-create]');
        var submit = form && form.querySelector('button[type="submit"]');
        if (submit) submit.disabled = input.value.trim().length === 0;
    });

    document.addEventListener('submit', function (event) {
        var form = event.target;
        if (!(form instanceof HTMLFormElement)) return;
        if (form.matches('[data-library-delete-folder]')) {
            const text = 'Playlists inside will remain in your library.';
            if (window.itFeedback) window.itFeedback.confirmSubmit(event, 'Delete folder?', text, 'Delete folder');
            else if (!window.confirm('Delete this folder? ' + text)) event.preventDefault();
            return;
        }
        if (!form.matches('[data-library-create]')) return;

        var input = form.querySelector('[data-library-name]');
        if (!(input instanceof HTMLInputElement)) return;
        input.value = input.value.trim();
        if (input.value.length === 0) {
            event.preventDefault();
            input.focus();
        }
    });
})();
