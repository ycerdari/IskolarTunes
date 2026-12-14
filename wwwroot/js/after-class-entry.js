(() => {
    document.querySelectorAll('.it-auth-field input[type=password]').forEach(input => {
        const box = document.createElement('div');
        box.className = 'ac-secret';
        const toggle = document.createElement('button');
        toggle.type = 'button';
        toggle.setAttribute('aria-controls', input.id);
        const label = input.labels[0]?.textContent.trim().toLowerCase() || 'password';
        toggle.setAttribute('aria-label', label.startsWith('confirm') ? 'Show confirmation password' : 'Show ' + label);
        toggle.setAttribute('aria-pressed', 'false');
        toggle.innerHTML = '<svg class="it-icon" viewBox="0 0 24 24" aria-hidden="true">' +
            '<path d="M2 12Q12-3 22 12Q12 27 2 12Z"/><circle cx="12" cy="12" r="3"/>' +
            '<path class="ac-eye-slash" d="M4 4l16 16"/></svg>';
        input.before(box);
        box.append(input, toggle);
        function reveal(visible) {
            input.type = visible ? 'text' : 'password';
            toggle.setAttribute('aria-pressed', String(visible));
        }
        toggle.addEventListener('click', () => reveal(input.type === 'password'));
        window.addEventListener('pagehide', () => reveal(false));
    });
})();
