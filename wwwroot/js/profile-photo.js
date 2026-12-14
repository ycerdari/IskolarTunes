(function register(mount) {
    window.addEventListener('it:init-page', mount);
    if (document.currentScript?.dataset.partialPage !== 'true') mount();
})(function mount() {
    'use strict';
    var editor = document.querySelector('[data-profile-photo]');
    if (!editor || editor.dataset.photoReady) return;
    editor.dataset.photoReady = 'true';

    var uploadForm = editor.querySelector('[data-photo-upload]');
    var removeForm = editor.querySelector('[data-photo-remove]');
    var input = uploadForm.querySelector('input[type="file"]');
    var preview = editor.querySelector('[data-photo-preview]');
    var initial = editor.querySelector('[data-photo-initial]');
    var status = document.getElementById('listenerPhotoStatus');
    var savedUrl = editor.getAttribute('data-photo-url') || '';
    var maxBytes = Number(editor.getAttribute('data-max-bytes'));
    var maxDimension = Number(editor.getAttribute('data-max-dimension'));
    var selection = 0;
    var validating = false;
    var busy = false;

    function showPicture(url) {
        if (url) preview.src = url;
        else preview.removeAttribute('src');
        preview.hidden = !url;
        initial.hidden = !!url;
    }

    function message(text, error) {
        status.textContent = text;
        status.classList.toggle('is-error', !!error);
    }

    function invalid(text) {
        validating = false;
        input.setCustomValidity(text);
        input.setAttribute('aria-invalid', 'true');
        showPicture(savedUrl);
        message(text, true);
    }

    input.addEventListener('change', function () {
        var current = ++selection;
        var file = input.files[0];
        input.setCustomValidity('');
        input.removeAttribute('aria-invalid');
        validating = false;
        if (!file) {
            showPicture(savedUrl);
            message('', false);
            return;
        }
        if (file.size > maxBytes) return invalid('Choose a picture of 5 MB or smaller.');
        if (file.type && !/^image\/(jpeg|png|webp)$/.test(file.type))
            return invalid('Choose a JPG, PNG or WebP picture.');

        validating = true;
        message('Checking your picture…', false);
        var reader = new FileReader();
        reader.onerror = function () {
            if (current === selection) invalid('This picture could not be read. Please choose another image.');
        };
        reader.onload = function () {
            if (current !== selection) return;
            var picture = new Image();
            picture.onerror = function () {
                if (current === selection) invalid('This picture could not be read. Choose a valid JPG, PNG or WebP image.');
            };
            picture.onload = function () {
                if (current !== selection) return;
                if (picture.naturalWidth !== picture.naturalHeight)
                    return invalid('Choose a square picture with equal width and height (1:1).');
                if (picture.naturalWidth > maxDimension)
                    return invalid('Choose a square picture up to 4096 × 4096 pixels.');
                validating = false;
                showPicture(reader.result);
                message(picture.naturalWidth + ' × ' + picture.naturalHeight + ' pixels · Ready to save.', false);
            };
            // Data URLs work within the app's existing image Content Security Policy.
            picture.src = reader.result;
        };
        reader.readAsDataURL(file);
    });

    function setBusy(value) {
        busy = value;
        editor.setAttribute('aria-busy', String(value));
        input.disabled = value;
        editor.querySelectorAll('button').forEach(function (button) { button.disabled = value; });
    }

    async function submit(event) {
        event.preventDefault();
        var form = event.currentTarget;
        if (busy) return;
        if (form === uploadForm && validating) {
            message('Your picture is still being checked. Please try saving in a moment.', false);
            return;
        }
        if (!form.reportValidity()) return;
        var body = new FormData(form);
        setBusy(true);
        message(form === uploadForm ? 'Saving your picture…' : 'Removing your picture…', false);
        try {
            var response = await fetch(form.action, {
                method: 'POST',
                credentials: 'same-origin',
                redirect: 'manual',
                headers: { 'Accept': 'application/json' },
                body: body
            });
            if (window.itCheckSessionExpired(response)) return;
            if (response.status === 413) throw new Error('Choose a picture of 5 MB or smaller.');
            var result = await response.json().catch(function () { return null; });
            if (!response.ok || !result || !result.ok)
                throw new Error(result && result.message || 'We could not update your picture. Please try again.');
            savedUrl = result.data.photoUrl || '';
            showPicture(savedUrl);
            removeForm.hidden = !result.data.hasPhoto;
            ++selection;
            validating = false;
            input.value = '';
            input.setCustomValidity('');
            input.removeAttribute('aria-invalid');
            message(result.message, false);
        } catch (error) {
            message(error.message || 'We could not update your picture. Please try again.', true);
        } finally {
            setBusy(false);
        }
    }

    uploadForm.addEventListener('submit', submit);
    removeForm.addEventListener('submit', submit);
});
