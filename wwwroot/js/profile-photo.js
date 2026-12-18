(function register(mount) {
    window.addEventListener('it:init-page', mount);
    if (document.currentScript?.dataset.partialPage !== 'true') mount();
})(function mount() {
    'use strict';
    // Keep the selected original local. Only the displayed square is included in FormData.
    function bindCrop(input, status, remove) {
        let revision = 0, source, controls, field, canvas, zoom, angle, x, y, pointer;
        const form = input.form;

        function tell(text, error = false) {
            status.textContent = text;
            status.classList.toggle('is-error', error);
            input.setCustomValidity(error ? text : '');
        }
        function clear() {
            revision++;
            source?.close?.();
            source = pointer = null;
            if (controls) controls.hidden = true;
            input.value = '';
            tell('');
        }
        function draw() {
            if (!source) return;
            const side = canvas.width;
            const ctx = canvas.getContext('2d');
            const radians = Number(angle.value) * Math.PI / 180;
            const c = Math.cos(radians), s = Math.sin(radians);
            const scale = Number(zoom.value) * side / Math.min(source.width, source.height);
            const w = source.width * scale, h = source.height * scale;
            // Keep the image under the center even after a quarter turn or a very large drag.
            const u = Math.max(-w / 2, Math.min(w / 2, x * c + y * s));
            const v = Math.max(-h / 2, Math.min(h / 2, y * c - x * s));
            x = u * c - v * s;
            y = u * s + v * c;
            ctx.fillStyle = '#29121a';
            ctx.fillRect(0, 0, side, side);
            ctx.save();
            ctx.translate(side / 2 + x, side / 2 + y);
            ctx.rotate(radians);
            ctx.imageSmoothingQuality = 'high';
            ctx.drawImage(source, -w / 2, -h / 2, w, h);
            ctx.restore();
            const percent = Number(zoom.value) * 100;
            controls.querySelector('[data-scale]').value = percent < 1 ? '<1%' : Math.round(percent) + '%';
            controls.querySelector('[data-degrees]').value = angle.value + '°';
        }
        function reset() {
            x = y = 0;
            zoom.value = '1';
            angle.value = '0';
            draw();
        }
        function prepare() {
            controls = form.querySelector('[data-photo-crop]');
            canvas = controls.querySelector('canvas');
            zoom = controls.querySelector('[data-zoom]');
            angle = controls.querySelector('[data-angle]');
            field = input.name;
            input.removeAttribute('name');
            // Both native multipart posts and the listener's fetch(new FormData(...)) fire this.
            form.addEventListener('formdata', event => {
                if (!source || remove?.checked) return;
                const encoded = canvas.toDataURL('image/jpeg', .91).split(',')[1];
                const bytes = Uint8Array.from(atob(encoded), ch => ch.charCodeAt(0));
                event.formData.set(field, new Blob([bytes], { type: 'image/jpeg' }), 'profile.jpg');
            });
            zoom.addEventListener('input', draw);
            angle.addEventListener('input', draw);
            controls.querySelector('[data-cancel]').addEventListener('click', () => { clear(); input.focus(); });
            controls.querySelector('[data-reset]').addEventListener('click', reset);
            controls.querySelector('[data-fit]').addEventListener('click', () => {
                x = y = 0;
                const radians = Number(angle.value) * Math.PI / 180;
                const c = Math.abs(Math.cos(radians)), s = Math.abs(Math.sin(radians));
                const { width, height } = source;
                const extent = Math.max(width * c + height * s, width * s + height * c);
                zoom.value = String(Math.min(width, height) / extent);
                draw();
            });
            controls.querySelectorAll('[data-turn]').forEach(button => button.addEventListener('click', () => {
                angle.value = String((Number(angle.value) + Number(button.dataset.turn) + 540) % 360 - 180);
                draw();
            }));
            canvas.addEventListener('pointerdown', event => {
                if (!event.isPrimary || event.button !== 0) return;
                canvas.setPointerCapture(event.pointerId);
                pointer = event;
            });
            canvas.addEventListener('pointermove', event => {
                if (pointer?.pointerId !== event.pointerId) return;
                const ratio = canvas.width / canvas.getBoundingClientRect().width;
                x += (event.clientX - pointer.clientX) * ratio;
                y += (event.clientY - pointer.clientY) * ratio;
                pointer = event;
                draw();
            });
            canvas.addEventListener('lostpointercapture', () => { pointer = null; });
            canvas.addEventListener('keydown', event => {
                const move = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[event.key];
                if (!move) return;
                event.preventDefault();
                x += move[0] * (event.shiftKey ? 32 : 4);
                y += move[1] * (event.shiftKey ? 32 : 4);
                draw();
            });
            remove?.addEventListener('change', () => { if (remove.checked) clear(); });
            form.addEventListener('reset', clear);
        }
        input.addEventListener('change', async () => {
            const file = input.files[0];
            if (!file) return clear();
            const selected = ++revision;
            if (!controls) prepare();
            if (remove) remove.checked = false;
            controls.hidden = true;
            source?.close?.();
            source = pointer = null;
            tell('Opening picture…');
            input.setCustomValidity('Wait for your picture to finish opening.');
            try {
                if (file.type && !/^image\/(png|jpeg|webp)$/i.test(file.type)) throw new Error();
                const decoded = await createImageBitmap(file, { imageOrientation: 'from-image' });
                if (revision !== selected || !input.isConnected) { decoded.close(); return; }
                source = decoded;
                controls.hidden = false;
                reset();
                tell('Save when you’re happy with the crop.');
            } catch {
                if (revision !== selected) return;
                clear();
                tell('Could not open this image. Try a valid JPG, PNG or WebP.', true);
                // An optional artist photo must not block other profile changes after a failed decode.
                if (!input.required) input.setCustomValidity('');
            }
        });
        return clear;
    }

    const artistInput = document.getElementById('Profile_ProfilePhoto');
    if (artistInput && !artistInput.dataset.cropReady) {
        artistInput.dataset.cropReady = 'true';
        bindCrop(artistInput, document.getElementById('artistPhotoStatus'),
            document.getElementById('Profile_RemoveProfilePhoto'));
    }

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
    var clearCrop = bindCrop(input, status);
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
            const avatar = document.querySelector('[data-listener-initial]');
            if (avatar) {
                avatar.classList.toggle('it-avatar-photo', !!savedUrl);
                if (savedUrl) {
                    const photo = new Image(44, 44);
                    photo.alt = '';
                    photo.src = savedUrl;
                    avatar.replaceChildren(photo);
                } else avatar.textContent = avatar.dataset.listenerInitial;
            }
            removeForm.hidden = !result.data.hasPhoto;
            clearCrop();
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
