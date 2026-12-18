(() => {
    'use strict';
    const dialog = document.getElementById('acConfirm');
    const toast = document.getElementById('acToast');
    const loading = document.getElementById('acLoading');
    const approved = new WeakSet();
    const symbols = {
        success: 'm5 12 4 4 10-10',
        favorite: 'M12 21 3.7 12a5.6 5.6 0 0 1 8.3-7.5A5.6 5.6 0 0 1 20.3 12Z',
        playlist: 'M3 5h14M3 10h10M3 15h6m5 2 2 2 5-6',
        error: 'M12 7v6m0 3v.1M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0'
    };
    let timer;

    function notify(message, kind = 'success') {
        if (!message) return;
        clearTimeout(timer);
        // Keep feedback in the active dialog's accessible tree when the player is expanded.
        const host = document.querySelector('dialog[open]') || document.body;
        if (toast.parentElement !== host) host.append(toast);
        toast.dataset.kind = kind;
        toast.querySelector('path').setAttribute('d', symbols[kind]);
        toast.querySelector('span').textContent = message;
        toast.classList.add('ac-visible');
        timer = setTimeout(() => {
            toast.classList.remove('ac-visible');
            toast.querySelector('span').textContent = '';
        }, kind === 'error' ? 6000 : 3200);
    }

    function ask(title, text, action) {
        if (!dialog?.showModal) return Promise.resolve(window.confirm(title + '\n' + text));
        if (dialog.open) return Promise.resolve(false);
        dialog.querySelector('h2').textContent = title;
        dialog.querySelector('p').textContent = text;
        dialog.querySelector('[value=accept]').textContent = action;
        dialog.returnValue = 'cancel';
        dialog.showModal();
        return new Promise(resolve => {
            dialog.addEventListener('close', () => resolve(dialog.returnValue === 'accept'), { once: true });
        });
    }

    async function confirmSubmit(event, title, text, action) {
        const form = event.target;
        if (approved.has(form) || event.defaultPrevented) return;
        event.preventDefault();
        const button = event.submitter;
        if (!await ask(title, text, action) || !form.isConnected) return;
        if (button && (button.disabled || button.form !== form)) return;
        // Re-enter the normal validation and partial navigation path exactly once.
        approved.add(form);
        try { form.requestSubmit(button || undefined); }
        finally { approved.delete(form); }
    }

    function startLoading() {
        const content = document.getElementById('content');
        if (!loading || !content) return;
        content.setAttribute('aria-busy', 'true');
        const delay = setTimeout(() => {
            loading.hidden = false;
        }, 220);
        return () => {
            clearTimeout(delay);
            loading.hidden = true;
            content.removeAttribute('aria-busy');
        };
    }

    window.addEventListener('favorite:changed', ({ detail }) => {
        if (typeof detail?.liked !== 'boolean') return;
        notify(detail.liked ? 'Added to liked songs' : 'Removed from liked songs',
            detail.liked ? 'favorite' : 'success');
    });
    document.addEventListener('submit', event => {
        const form = event.target;
        if (!form.dataset?.review || event.defaultPrevented) return;
        let impact = form.dataset.impact || '';
        if (form.dataset.transfer) {
            const label = name => form.elements.namedItem(name).selectedOptions[0]?.textContent.trim();
            impact = label('SourceUserId') + ' → ' + label('DestinationUserId') + '. ' + impact;
        }
        confirmSubmit(event, form.dataset.review, impact, event.submitter?.textContent.trim() || 'Confirm');
    }, true);
    window.itFeedback = { ask, confirmSubmit, notify, startLoading };
})();
