(() => {
    const form = document.querySelector('[data-upload-form]');
    if (!form) return;

    const audioInput = form.querySelector('[data-audio-file]');
    const audioMeta = form.querySelector('[data-audio-meta]');
    const titleInput = form.querySelector('[data-track-title]');
    const submitButton = form.querySelector('[data-upload-submit]');
    const progress = form.querySelector('[data-upload-progress]');
    const releaseType = form.querySelector('[data-release-type]');
    const customRelease = form.querySelector('[data-custom-release]');
    const useExistingRelease = form.querySelector('[data-use-existing-release]');
    const existingRelease = form.querySelector('[data-existing-release]');
    const releaseTitle = form.querySelector('[data-release-title]');
    const audioPreview = form.querySelector('[data-audio-preview]');
    const customGenre = form.querySelector('[data-custom-genre]');
    const genreCount = form.querySelector('[data-genre-count]');
    const genreLimit = form.querySelector('[data-genre-limit]');
    const genreChoices = [...form.querySelectorAll('[data-genre-choice]')];
    const visibilityChoices = [...form.querySelectorAll('[data-visibility]')];
    const summary = form.querySelector('[data-release-summary]');
    const hint = form.querySelector('[data-visibility-hint]');
    const proofTitle = form.querySelector('[data-proof-title]');
    const audioClear = form.querySelector('[data-clear-audio]');
    const coverClear = form.querySelector('[data-clear-cover]');
    const coverInput = form.querySelector('[data-cover-file]');
    const jacket = form.querySelector('[data-cover-proof]');
    const label = form.querySelector('[data-cover-label]');
    const info = form.querySelector('[data-cover-info]');
    const savedCover = jacket?.getAttribute('src');
    const savedAudio = audioMeta?.textContent.trim();
    const genreSearch = form.querySelector('[data-find-genre]');
    const genreResults = form.querySelector('[data-genre-results]');
    let objectUrl, coverUrl, pendingCover;
    let typedTitle = useExistingRelease?.checked ? '' : releaseTitle?.value || '';

    const updateProof = () => {
        if (proofTitle) proofTitle.textContent = titleInput?.value.trim() || 'Untitled track';
    };
    let automaticTitle = null;
    titleInput?.addEventListener('input', () => {
        automaticTitle = null;
        updateProof();
    });

    const updateSubmitLabel = () => {
        const selected = visibilityChoices.find(choice => choice.checked);
        if (!selected || !submitButton) return;
        const help = {
            Public: 'Listeners can find this track in Browse and Search.',
            Unlisted: 'This track stays out of Browse and Search.',
            Draft: 'Saved in Studio. Listeners cannot play a draft.'
        }[selected.value];
        if (hint) hint.textContent = help;
        if (summary) summary.textContent = selected.value + ' · ' + help;
        submitButton.textContent = selected.value === 'Public'
            ? 'Publish track'
            : selected.value === 'Unlisted' ? 'Save as unlisted' : 'Save draft';
    };

    const updateExistingReleases = () => {
        if (!existingRelease) return;
        const options = [...existingRelease.options].filter(option => option.value);
        options.forEach(option => {
            option.hidden = option.dataset.releaseType !== releaseType?.value;
        });
        const selected = existingRelease.selectedOptions[0];
        if (selected?.hidden) existingRelease.value = '';
        if (useExistingRelease?.checked && releaseTitle) {
            const current = existingRelease.selectedOptions[0];
            releaseTitle.value = current?.value ? current.dataset.releaseTitle || current.textContent.trim() : '';
        }
        if (!coverInput?.files?.length) showSavedCover();
    };

    const updateReleaseType = () => {
        if (customRelease) customRelease.hidden = releaseType?.value !== 'Others';
        updateExistingReleases();
    };

    const updateExistingReleaseState = () => {
        const enabled = useExistingRelease?.checked === true;
        if (existingRelease) {
            existingRelease.hidden = !enabled;
            existingRelease.disabled = !enabled;
            existingRelease.required = enabled;
        }
        if (releaseTitle) {
            if (enabled && !releaseTitle.readOnly) typedTitle = releaseTitle.value;
            if (!enabled && releaseTitle.readOnly) releaseTitle.value = typedTitle;
            releaseTitle.readOnly = enabled;
            releaseTitle.required = !enabled;
        }
        updateExistingReleases();
    };

    const browser = form.querySelector('[data-release-browser]');
    if (browser && existingRelease && useExistingRelease && releaseType && window.fetch) {
        const query = browser.querySelector('input');
        const back = browser.querySelector('[data-release-back]');
        const next = browser.querySelector('[data-release-next]');
        const retry = browser.querySelector('[data-release-retry]');
        const status = browser.querySelector('[data-release-status]');
        let timer, current, page = 1;
        function cancelRead() {
            clearTimeout(timer);
            current?.abort();
            current = null;
        }
        async function load(number) {
            cancelRead();
            const controller = current = new AbortController();
            const type = releaseType.value;
            const url = new URL(browser.dataset.url, location.href);
            url.search = new URLSearchParams({ type, q: query.value.trim(), page: number });
            status.textContent = 'Finding releases…';
            back.hidden = next.hidden = retry.hidden = true;
            try {
                const response = await fetch(url, { signal: controller.signal, headers: { Accept: 'application/json' } });
                if (!response.ok) throw new Error();
                const data = await response.json();
                if (controller !== current) return;
                // Keep a selected release across searches. Never silently select the first result.
                const selected = existingRelease.selectedOptions[0];
                const options = [existingRelease.options[0]];
                if (selected?.value && selected.dataset.releaseType === type) options.push(selected);
                for (const item of data.items) {
                    if (String(item.id) === selected?.value) continue;
                    const option = new Option(item.title, String(item.id));
                    option.dataset.releaseType = type;
                    option.dataset.releaseTitle = item.title;
                    if (item.cover) option.dataset.releaseCover = item.cover;
                    options.push(option);
                }
                const value = selected?.value || '';
                existingRelease.replaceChildren(...options);
                existingRelease.value = value;
                updateExistingReleases();
                page = number;
                back.hidden = page === 1;
                next.hidden = !data.more;
                status.textContent = (data.items.length ? 'Page ' + page + ' · ' + data.items.length + ' found' : 'No matches')
                    + (value ? ' · Selection kept' : '');
            } catch {
                if (controller !== current) return;
                status.textContent = 'Could not refresh the list.';
                retry.hidden = false;
                retry.onclick = () => load(number);
            }
        }
        function reset() {
            cancelRead();
            query.value = '';
            browser.hidden = !useExistingRelease.checked;
            if (!browser.hidden) load(1);
        }
        query.addEventListener('input', () => {
            cancelRead();
            back.hidden = next.hidden = retry.hidden = true;
            timer = setTimeout(() => load(1), 250);
        });
        query.addEventListener('keydown', event => {
            if (event.key === 'Enter') { event.preventDefault(); load(1); }
        });
        back.addEventListener('click', () => load(page - 1));
        next.addEventListener('click', () => load(page + 1));
        // Run after the form has synchronized the release type and title.
        form.addEventListener('change', event => {
            if (event.target === useExistingRelease || event.target === releaseType) reset();
        });
        window.addEventListener('pagehide', cancelRead);
        window.addEventListener('pageshow', event => { if (event.persisted) reset(); });
        window.addEventListener('DOMContentLoaded', reset, { once: true });
    }

    const updateGenreState = () => {
        const selected = genreChoices.filter(choice => choice.checked);
        if (genreCount) genreCount.textContent = String(selected.length);
        const term = genreSearch?.value.trim().toLocaleLowerCase() || '';
        let matches = 0;
        for (const choice of genreChoices) {
            const chip = choice.closest('label');
            const match = chip.textContent.toLocaleLowerCase().includes(term);
            chip.hidden = !match && !choice.checked;
            if (match) matches++;
        }
        if (genreResults) genreResults.textContent = term
            ? (matches ? matches + (matches === 1 ? ' match' : ' matches') : 'No matches. Try another genre.')
            : 'Pick 1 to 5 genres.';
        if (customGenre) customGenre.hidden = !selected.some(choice => choice.dataset.otherGenre === 'true');
    };

    if (genreSearch) {
        genreSearch.parentElement.hidden = false;
        genreSearch.addEventListener('input', updateGenreState);
        genreSearch.addEventListener('keydown', event => {
            if (event.key === 'Enter') event.preventDefault();
        });
    }

    // Preview only local files. The server remains responsible for content validation.
    function checkFile(input, file) {
        const max = Number(input.dataset.maxBytes);
        const extensions = input.accept.toLowerCase().split(',');
        let message = '';
        if (file && !extensions.some(ext => file.name.toLowerCase().endsWith(ext)))
            message = 'Choose one of the supported formats listed here.';
        else if (file && max > 0 && file.size > max)
            message = 'This file exceeds the size limit shown here.';
        input.setCustomValidity(message);
        input.setAttribute('aria-invalid', String(!!message));
        return message;
    }

    function displayCover(source) {
        for (const image of [jacket, label]) {
            if (!image) continue;
            image.hidden = !source;
            if (source) image.src = source;
            else image.removeAttribute('src');
        }
    }

    function showSavedCover() {
        // A saved track image has priority. A release jacket is a preview only.
        const releaseCover = useExistingRelease?.checked && existingRelease?.selectedOptions[0]?.dataset.releaseCover;
        displayCover(savedCover || releaseCover);
        if (info) info.textContent = savedCover ? 'Saved cover' :
            releaseCover ? 'Showing release artwork' : 'No image selected';
    }

    function clearCover() {
        pendingCover = null;
        if (coverUrl) URL.revokeObjectURL(coverUrl);
        coverUrl = null;
    }

    function previewCover() {
        const file = coverInput.files?.[0];
        clearCover();
        showSavedCover();
        coverClear.hidden = !file;
        const error = checkFile(coverInput, file);
        if (error || !file) {
            if (error) info.textContent = error;
            return;
        }
        const probe = pendingCover = new Image();
        coverUrl = URL.createObjectURL(file);
        info.textContent = 'Opening cover…';
        probe.onload = () => {
            if (probe !== pendingCover) return;
            displayCover(coverUrl);
            info.textContent = file.name + ' · ' + probe.naturalWidth + ' × ' + probe.naturalHeight;
            pendingCover = null;
        };
        probe.onerror = () => {
            if (probe !== pendingCover) return;
            clearCover();
            showSavedCover();
            info.textContent = 'Could not preview this image. Check it before saving.';
        };
        probe.src = coverUrl;
    }
    coverInput?.addEventListener('change', previewCover);
    coverClear?.addEventListener('click', () => {
        coverInput.value = '';
        previewCover();
        coverInput.focus();
    });

    function clearAudio() {
        if (!audioPreview) return;
        audioPreview.onloadedmetadata = audioPreview.onerror = null;
        audioPreview.pause();
        audioPreview.removeAttribute('src');
        audioPreview.hidden = true;
        audioPreview.load();
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        objectUrl = null;
    }

    function previewAudio() {
        const file = audioInput.files?.[0];
        clearAudio();
        audioClear.hidden = !file;
        if (automaticTitle !== null && titleInput.value === automaticTitle) {
            titleInput.value = '';
            updateProof();
        }
        automaticTitle = null;
        const error = checkFile(audioInput, file);
        if (!file || error) {
            audioMeta.textContent = error || savedAudio;
            return;
        }
        if (titleInput && !titleInput.value.trim()) {
            automaticTitle = titleInput.value = file.name.replace(/\.[^.]+$/, '').slice(0, 80);
            updateProof();
        }
        const current = objectUrl = URL.createObjectURL(file);
        const description = file.name + ' · ' + (file.size / 1048576).toFixed(2) + ' MB';
        audioMeta.textContent = description + ' · Reading length…';
        audioPreview.hidden = false;
        audioPreview.onloadedmetadata = () => {
            if (current !== objectUrl) return;
            const length = Number.isFinite(audioPreview.duration) ? Math.ceil(audioPreview.duration) : 0;
            const seconds = String(length % 60).padStart(2, '0');
            audioMeta.textContent = description + (length ? ' · ' + Math.floor(length / 60) + ':' + seconds : '');
        };
        audioPreview.onerror = () => {
            if (current === objectUrl) audioMeta.textContent = description + ' · Preview unavailable in this browser.';
        };
        audioPreview.src = current;
        audioPreview.load();
    }
    audioInput?.addEventListener('change', previewAudio);
    audioClear?.addEventListener('click', () => {
        audioInput.value = '';
        previewAudio();
        audioInput.focus();
    });
    window.addEventListener('pagehide', event => {
        if (event.persisted) return;
        clearCover();
        clearAudio();
    });

    // Native preview controls remain the only source of playback state.
    const syncPreview = () => {
        const moving = [...form.querySelectorAll('audio')].some(audio =>
            !audio.paused && !audio.ended && audio.readyState >= 3);
        form.classList.toggle('previewing', moving && !document.hidden);
    };
    for (const event of ['playing', 'pause', 'ended', 'waiting', 'emptied', 'error'])
        form.addEventListener(event, syncPreview, true);
    document.addEventListener('visibilitychange', syncPreview);

    const dropzone = form.querySelector('[data-dropzone]');
    dropzone?.addEventListener('dragover', event => {
        event.preventDefault();
        dropzone.classList.add('is-dragging');
    });
    dropzone?.addEventListener('dragleave', () => dropzone.classList.remove('is-dragging'));
    dropzone?.addEventListener('drop', event => {
        event.preventDefault();
        dropzone.classList.remove('is-dragging');
        const file = event.dataTransfer?.files?.[0];
        if (!file || !audioInput) return;
        const transfer = new DataTransfer();
        transfer.items.add(file);
        audioInput.files = transfer.files;
        audioInput.dispatchEvent(new Event('change', { bubbles: true }));
    });
    genreChoices.forEach(choice => choice.addEventListener('change', () => {
        const selected = genreChoices.filter(item => item.checked);
        if (selected.length > 5) {
            choice.checked = false;
            if (genreLimit) {
                genreLimit.hidden = false;
                window.setTimeout(() => { genreLimit.hidden = true; }, 4000);
            }
        }
        updateGenreState();
    }));

    releaseType?.addEventListener('change', updateReleaseType);
    useExistingRelease?.addEventListener('change', updateExistingReleaseState);
    existingRelease?.addEventListener('change', updateExistingReleases);
    visibilityChoices.forEach(choice => choice.addEventListener('change', updateSubmitLabel));
    const stop = form.querySelector('[data-stop-upload]');
    const message = form.querySelector('[data-upload-message]');
    const meter = form.querySelector('progress');
    let request;
    stop?.addEventListener('click', () => request?.abort());

    function sendUpload() {
        const xhr = request = new XMLHttpRequest();
        const uncertain = 'Save could not be confirmed. Check My tracks before retrying.';
        const finish = text => {
            if (request !== xhr) return;
            request = null;
            submitButton.disabled = false;
            stop.hidden = meter.hidden = true;
            message.textContent = text;
        };
        xhr.open('POST', form.action);
        xhr.responseType = 'json';
        xhr.setRequestHeader('X-Studio-Upload', '1');
        xhr.timeout = 300000;
        xhr.onabort = () => finish('Upload stopped. Check My tracks before retrying.');
        xhr.onerror = xhr.ontimeout = () => finish(uncertain);
        xhr.onload = () => {
            if (xhr.status === 422 && Array.isArray(xhr.response?.errors))
                return finish(xhr.response.errors.join(' '));
            if (xhr.status === 413) return finish('File too large. Choose a smaller file.');
            const target = xhr.response?.redirect;
            if (xhr.status === 200 && typeof target === 'string' && target.startsWith('/')
                && new URL(target, location.href).origin === location.origin) {
                location.assign(target);
                return;
            }
            finish(uncertain);
        };
        meter.hidden = stop.hidden = false;
        meter.value = 0;
        message.textContent = 'Uploading 0%';
        xhr.upload.onprogress = event => {
            if (!event.lengthComputable || !event.total) return;
            meter.value = Math.floor(100 * event.loaded / event.total);
            message.textContent = 'Uploading ' + meter.value + '%';
        };
        xhr.upload.onload = () => {
            stop.hidden = true;
            meter.value = 100;
            message.textContent = 'Uploaded 100% · Saving…';
        };
        xhr.send(new FormData(form));
    }

    form.addEventListener('submit', event => {
        if (event.defaultPrevented) return;
        if (submitButton?.disabled) {
            event.preventDefault();
            return;
        }
        if (submitButton) submitButton.disabled = true;
        if (progress) progress.hidden = false;
        if (stop && message && meter && window.XMLHttpRequest && window.FormData) {
            event.preventDefault();
            sendUpload();
        }
    });

    window.addEventListener('pageshow', event => {
        if (!event.persisted) return;
        if (submitButton) submitButton.disabled = false;
        if (progress) progress.hidden = true;
    });

    updateExistingReleaseState();
    updateReleaseType();
    updateProof();
    form.querySelector('.it-upload-errors')?.focus();
    updateGenreState();
    updateSubmitLabel();
})();
