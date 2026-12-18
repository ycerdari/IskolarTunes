(function () {
    function token(scope) {
        var el = scope.querySelector('input[name="__RequestVerificationToken"]');
        return el ? el.value : '';
    }

    function announce(message) {
        if (typeof window.itAnnounceStatus === 'function') window.itAnnounceStatus(message);
    }

    function handleSessionExpiry(response) {
        return typeof window.itCheckSessionExpired === 'function' && window.itCheckSessionExpired(response);
    }

    function dialogsRoot() { return document.getElementById('dedicationDialogs'); }

    var activeFilter = 'public';
    var boardPage = 1;
    var boardSearch = '';
    var boardSort = 'recent';
    var boardSearchTimer = null;

    var readerVersion = 0;
    window.addEventListener('it:before-swap', function () { readerVersion++; });

    var editorVersion = 0;

    async function dockComposer(url, opener) {
        var dock = document.getElementById('dedDock');
        if (!dock) return;
        var version = ++editorVersion;
        var current = dock.querySelector('dialog[open]');
        if (current && current.dataset.url === url && opener) {
            setMode(current, false);
            current.querySelector('[name=toName]').focus();
            return;
        }
        if (current && current.dataset.dirty && !window.confirm('Replace your unfinished dedication?')) return;
        try {
            var res = await fetch(url, { credentials: 'same-origin', redirect: 'manual' });
            if (handleSessionExpiry(res)) return;
            if (!res.ok) throw new Error();
            var html = await res.text();
            if (version !== editorVersion || !dock.isConnected) return;
            dock.innerHTML = html;
            var dialog = dock.querySelector('#dedicationComposer');
            dialog.dataset.url = url;
            dialog.addEventListener('input', function () { dialog.dataset.dirty = 'true'; });
            dialog.addEventListener('close', function () {
                dock.hidden = true;
                if (opener && opener.isConnected) opener.focus();
            });
            dock.hidden = false;
            if (window.matchMedia('(max-width: 999px)').matches) dialog.showModal();
            else dialog.setAttribute('open', '');
            setupPreview(dialog);
            if (opener) {
                dialog.scrollIntoView({block:'nearest'});
                dialog.querySelector('[name=toName]').focus({preventScroll:true});
            }
        } catch (_) {
            dock.hidden = true;
            announce('Could not load the designer. Select Create dedication to retry.');
        }
    }

    function setMode(dialog, preview) {
        dialog.querySelector('.ded-editor-fields').hidden = preview;
        dialog.querySelector('.ded-editor-preview').hidden = !preview;
        dialog.querySelectorAll('[data-ded-mode]').forEach(function (button) {
            button.setAttribute('aria-pressed', String((button.dataset.dedMode === 'preview') === preview));
        });
        refreshPreview(dialog);
    }

    async function loadInto(url, openId, opener) {
        if (openId === 'dedicationComposer') return dockComposer(url, opener);
        var root = dialogsRoot();
        if (!root || !url) return;
        var version = ++readerVersion;
        function current() { return version === readerVersion && root === dialogsRoot(); }
        try {
            var res = await fetch(url, { credentials: 'same-origin', redirect: 'manual' });
            if (!current() || handleSessionExpiry(res)) return;
            if (!res.ok) throw new Error();
            var html = await res.text();
            if (!current()) return;
            root.innerHTML = html;
            var dialog = document.getElementById(openId);
            if (!dialog || typeof dialog.showModal !== 'function') throw new Error();
            dialog.addEventListener?.('close', function () {
                if (current() && opener?.isConnected) opener.focus();
            }, { once:true });
            dialog.showModal();

        } catch (_) {
            if (!current()) return;
            var box = document.createElement('p');
            box.className = 'sig-note-error';
            box.setAttribute('role', 'alert');
            box.textContent = openId === 'dedicationReader' ? 'This dedication could not be opened. ' : 'The composer could not be opened. ';
            var retry = document.createElement('button');
            retry.type = 'button';
            retry.className = 'it-link';
            retry.textContent = 'Try again';
            retry.addEventListener('click', function () {
                retry.disabled = true;
                loadInto(url, openId, opener);
            }, { once:true });
            box.append(retry);
            root.replaceChildren(box);
            retry.focus();
        }
    }

    window.itOpenDedication = function (url, opener) { return loadInto(url, 'dedicationReader', opener); };

    function openLinkedNote() {
        var params = new URLSearchParams(window.location.search);
        var id = params.get('note');
        var key = params.get('key');
        if (id && /^[1-9][0-9]*$/.test(id) && document.getElementById('dedicationsWall')) {
            loadInto('/dedications/details/' + encodeURIComponent(id) +
                (key && /^[0-9a-f]{32}$/.test(key) ? '?key=' + encodeURIComponent(key) : ''), 'dedicationReader', null);
        }
    }

    async function loadWall() {
        var host = document.getElementById('dedicationsWall');
        if (!host) return;
        if (host.dataset.loading === 'true') { host.dataset.reload = 'true'; return; }

        if (!host.closest('.ded-workspace')) {
            var workspace = document.createElement('div');
            workspace.className = 'ded-workspace';
            host.before(workspace);
            workspace.append(host);
            var dock = document.createElement('aside');
            dock.id = 'dedDock';
            dock.hidden = true;
            workspace.append(dock);
            if (window.matchMedia('(min-width: 1000px)').matches && dialogsRoot())
                dockComposer(dialogsRoot().dataset.composeUrl, null);
        }
        function showLoadError() {
            host.replaceChildren();
            var message = document.createElement('p');
            message.className = 'it-muted';
            message.textContent = 'Could not load dedications right now.';
            var retry = document.createElement('button');
            retry.type = 'button';
            retry.className = 'it-link';
            retry.textContent = 'Try again';
            retry.addEventListener('click', loadWall, { once: true });
            host.append(message, retry);
            announce('Could not load dedications right now.');
        }

        var url = host.getAttribute('data-wall-url');
        if (url) url += '?filter=' + encodeURIComponent(activeFilter) + '&search=' + encodeURIComponent(boardSearch) + '&sort=' + encodeURIComponent(boardSort) + '&page=' + boardPage;
        if (!url) { showLoadError(); return; }

        var controller = new AbortController();
        host.dataset.loading = 'true';
        host.setAttribute('aria-busy', 'true');
        var timeout = window.setTimeout(function () { controller.abort(); }, 8000);
        try {
            var res = await fetch(url, {
                credentials: 'same-origin',
                redirect: 'manual',
                signal: controller.signal
            });
            if (handleSessionExpiry(res)) return;
            if (!res.ok) { showLoadError(); return; }
            var html = await res.text();
            var refocus = document.activeElement && document.activeElement.id === 'dedSearch';
            host.innerHTML = html;
            var searchBox = host.querySelector('#dedSearch');
            var sortBox = host.querySelector('#dedSort');
            if (searchBox) searchBox.value = boardSearch;
            if (refocus && searchBox) searchBox.focus({preventScroll:true});
            if (sortBox) sortBox.value = boardSort;
            host.querySelectorAll('[data-ded-filter]').forEach(function (button) {
                button.setAttribute('aria-pressed', String(button.dataset.dedFilter === activeFilter));
            });
            var status = host.querySelector('#dedBoardStatus');
            if (status && activeFilter === 'mine') status.textContent = '♙　My Dedications — Manage your posted notes (edit, duplicate, archive, or delete).';
            if (status && activeFilter === 'public') status.textContent = '♧　Public Board — Notes shared with everyone.';
            if (status && activeFilter === 'archived') status.textContent = 'Archived notes are hidden from the public board. Restore them anytime.';
        } catch (error) {
            showLoadError();
        } finally {
            window.clearTimeout(timeout);
            host.dataset.loading = 'false';
            host.removeAttribute('aria-busy');
            if (host.dataset.reload === 'true') { host.dataset.reload = 'false'; loadWall(); }
        }
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', loadWall, { once: true });
    } else {
        loadWall();
    }
    window.addEventListener('it:init-page', function () {
        loadWall();
        openLinkedNote();
    });
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', openLinkedNote, { once:true });
    } else {
        openLinkedNote();
    }

    document.addEventListener('click', function (e) {
        var target = e.target instanceof Element ? e.target : null;
        if (!target) return;

        var mode = target.closest('[data-ded-mode]');
        if (mode) {
            setMode(mode.closest('dialog'), mode.dataset.dedMode === 'preview');
            return;
        }
        if (target.closest('[data-ded-clear]')) {
            var editor = target.closest('dialog');
            editor.querySelector('form').reset();
            delete editor.dataset.dirty;
            setMode(editor, false);
            return;
        }
        var share = target.closest('[data-ded-copy-link]');
        if (share) {
            var shareKey = share.getAttribute('data-ded-share-key');
            var link = window.location.origin + '/dedications?note=' +
                encodeURIComponent(share.getAttribute('data-ded-copy-link')) +
                (shareKey && /^[0-9a-f]{32}$/.test(shareKey) ? '&key=' + encodeURIComponent(shareKey) : '');
            var label = share.querySelector('span');
            var field = share.parentElement.querySelector('.ded-manual-link');
            function manualCopy() {
                field.value = link;
                field.hidden = false;
                field.focus();
                field.select();
                label.textContent = 'Copy link';
                announce('Link selected. Use your device’s Copy command.');
            }
            if (navigator.clipboard && navigator.clipboard.writeText) {
                navigator.clipboard.writeText(link).then(function () {
                    field.hidden = true;
                    label.textContent = 'Link copied';
                    window.setTimeout(function () { label.textContent = 'Copy link'; }, 2000);
                }).catch(manualCopy);
            } else {
                manualCopy();
            }
            return;
        }

        var control = target.closest('[data-sender-control]');
        if (control) {
            manageOwn('/dedications/control', {id: control.dataset.note, mode: control.dataset.senderControl,
                key: control.dataset.key || ''}, control);
            return;
        }
        var pager = target.closest('[data-board-page]');
        if (pager) {
            e.preventDefault();
            boardPage = Number(pager.dataset.boardPage);
            loadWall();
            return;
        }
        var step = target.closest('[data-song-step]');
        if (step) {
            var songForm = step.closest('form');
            findSongs(songForm, Number(songForm.dataset.songPage || 1) + Number(step.dataset.songStep));
            return;
        }
        var filterBtn = target.closest('[data-ded-filter]');
        if (filterBtn) {
            boardPage = 1;
            activeFilter = filterBtn.getAttribute('data-ded-filter') || 'public';
            loadWall();
            return;
        }

        if (target.closest('[data-ded-compose]')) {
            var composeRoot = dialogsRoot();
            if (composeRoot) loadInto(composeRoot.getAttribute('data-compose-url'), 'dedicationComposer', target);
            return;
        }

        var editButton = target.closest('[data-ded-edit]');
        if (editButton) {
            var previousDialog = editButton.closest('dialog');
            if (previousDialog) previousDialog.close();
            loadInto('/dedications/edit/' + encodeURIComponent(editButton.getAttribute('data-ded-edit')), 'dedicationComposer', editButton);
            return;
        }

        var duplicateButton = target.closest('[data-ded-duplicate]');
        if (duplicateButton) {
            loadInto('/dedications/duplicate/' + encodeURIComponent(duplicateButton.getAttribute('data-ded-duplicate')),
                'dedicationComposer', duplicateButton);
            return;
        }

        var archiveButton = target.closest('[data-ded-archive]');
        if (archiveButton) {
            manageOwn('/dedications/archive/' + encodeURIComponent(archiveButton.getAttribute('data-ded-archive')),
                { archived: archiveButton.getAttribute('data-archived') }, archiveButton);
            return;
        }

        var deleteButton = target.closest('[data-ded-delete]');
        if (deleteButton) {
            if (window.confirm('Delete your dedication? This removes it from your collection and the public board.')) {
                manageOwn('/dedications/delete/' + encodeURIComponent(deleteButton.getAttribute('data-ded-delete')), {}, deleteButton);
            }
            return;
        }

        if (target.closest('#dedicateBtn')) {
            var composeRoot = dialogsRoot();
            if (composeRoot) loadInto(composeRoot.getAttribute('data-compose-url'), 'dedicationComposer', target.closest('#dedicateBtn'));
            return;
        }

        var note = target.closest('[data-dedication-url]');
        if (note) {
            window.itOpenDedication(note.getAttribute('data-dedication-url'), note);
            return;
        }

        var playBtn = target.closest('[data-ded-play]');
        if (playBtn) {
            var id = playBtn.getAttribute('data-ded-play');
            var dialog = playBtn.closest('dialog');
            if (dialog) dialog.close();
            if (typeof window.itPlayTrack === 'function') window.itPlayTrack(id, playBtn.getAttribute('data-title'), playBtn.getAttribute('data-artist'), playBtn);
            return;
        }

        if (target.closest('[data-close-dialog]')) {
            var dlg = target.closest('dialog');
            if (dlg) dlg.close();
            return;
        }

        var reportBtn = target.closest('[data-report]');
        if (reportBtn) {
            var dialogForToken = reportBtn.closest('dialog');
            if (!dialogForToken) return;

            reportBtn.disabled = true;
            var body = new URLSearchParams();
            body.set('id', reportBtn.getAttribute('data-report'));
            if (reportBtn.getAttribute('data-report-key'))
                body.set('key', reportBtn.getAttribute('data-report-key'));

            fetch('/dedications/report', {
                method: 'POST',
                credentials: 'same-origin',
                redirect: 'manual',
                headers: {
                    'RequestVerificationToken': token(dialogForToken),
                    'Content-Type': 'application/x-www-form-urlencoded'
                },
                body: body.toString()
            })
                .then(function (res) {
                    if (handleSessionExpiry(res)) return null;
                    if (!res.ok) throw new Error('Report request failed with status ' + res.status);
                    return res.json();
                })
                .then(function (data) {
                    if (!data) return;
                    announce(data.ok ? data.message : (data.message || 'Could not send the report.'));
                })
                .catch(function () { announce('Could not send the report.'); })
                .finally(function () { reportBtn.disabled = false; });
        }
    });

    document.addEventListener('change', function (e) {
        var target = e.target;
        if (!target) return;
        if (target.id === 'dedSort') {
            boardPage = 1;
            boardSort = target.value;
            loadWall();
        } else if (target.closest && target.closest('#dedicationComposer')) {
            refreshPreview(target.closest('#dedicationComposer'));
        }
    });

    document.addEventListener('input', function (e) {
        if (e.target && e.target.id === 'dedSearch') {
            boardPage = 1;
            boardSearch = e.target.value;
            if (boardSearchTimer) window.clearTimeout(boardSearchTimer);
            boardSearchTimer = window.setTimeout(loadWall, 350);
            return;
        }
        if (e.target && e.target.closest && e.target.closest('#dedicationComposer'))
            refreshPreview(e.target.closest('#dedicationComposer'));
        if (e.target && e.target.id === 'dedicationMessage') {
            var counter = document.getElementById('dedicationCounter');
            if (counter) counter.textContent = e.target.value.length + ' / 140';
        }
    });

    function setupPreview(dialog) {
        dialog.addEventListener('invalid', function () { setMode(dialog, false); }, true);
        refreshPreview(dialog);
    }

    function refreshPreview(dialog) {
        if (!dialog || !dialog.querySelector) return;
        var form = dialog.querySelector('#dedicationForm');
        var preview = dialog.querySelector('#dedicationPreview');
        if (!form || !preview) return;
        function choice(key, fallback) {
            var selected = form.querySelector('input[name="' + key + '"]:checked');
            return selected ? selected.value : fallback;
        }
        preview.className = 'ded-preview-note paper-' + choice('paperTemplate', 'notebook') +
            ' ink-' + choice('paperColor', 'cream') + ' font-' + choice('handwriting', 'diary');
        var recipient = form.querySelector('input[name="toName"]');
        var message = form.querySelector('textarea[name="message"]');
        var song = form.querySelector('select[name="trackId"]');
        var toEl = preview.querySelector('[data-preview-to]');
        var msgEl = preview.querySelector('[data-preview-message]');
        var songEl = preview.querySelector('[data-preview-song]');
        var stickerEl = preview.querySelector('[data-preview-sticker]');
        if (toEl) toEl.textContent = 'Para kay ' + (recipient && recipient.value.trim() || 'someone special');
        if (msgEl) msgEl.textContent = message && message.value.trim() || 'Your story starts here… ♡';
        if (songEl) songEl.textContent = '♫ ' + (song && song.selectedIndex >= 0 ? song.options[song.selectedIndex].text : 'Choose a song');
        if (stickerEl) stickerEl.dataset.sticker = choice('sticker', 'heart');
        var counter = dialog.querySelector('#dedicationCounter');
        if (counter && message) counter.textContent = message.value.length + ' / 140';
    }

    async function findSongs(form, page) {
        if (form.songRequest) form.songRequest.abort();
        var controller = new AbortController();
        form.songRequest = controller;
        var status = form.querySelector('[data-song-status]');
        var select = form.querySelector('[name=trackId]');
        var term = form.querySelector('[data-song-search]').value.trim();
        status.textContent = 'Finding songs…';
        try {
            var res = await fetch('/dedications/songs?' + new URLSearchParams({search:term,page:page}),
                {signal:controller.signal,redirect:'manual'});
            if (handleSessionExpiry(res)) return;
            if (!res.ok) throw new Error();
            var data = await res.json();
            if (controller.signal.aborted) return;
            var chosen = select.value ? select.selectedOptions[0] : null;
            select.replaceChildren(new Option('Choose a song…', ''));
            if (chosen) select.add(chosen);
            data.tracks.forEach(function (song) {
                if (!chosen || String(song.id) !== chosen.value)
                    select.add(new Option(song.title + ' · ' + song.artistName, song.id));
            });
            select.value = chosen ? chosen.value : '';
            form.dataset.songPage = String(page);
            form.querySelector('[data-song-step="-1"]').hidden = page <= 1;
            form.querySelector('[data-song-step="1"]').hidden = !data.more;
            status.textContent = data.tracks.length ? 'Song page ' + page : 'No matches';
        } catch (err) {
            if (!controller.signal.aborted) status.textContent = 'Search unavailable. Try again.';
        }
    }

    document.addEventListener('input', function (event) {
        if (!event.target.matches('[data-song-search]')) return;
        var form = event.target.form;
        clearTimeout(form.songTimer);
        if (form.songRequest) form.songRequest.abort();
        form.songTimer = setTimeout(function () { findSongs(form, 1); }, 250);
    });

    async function manageOwn(url, payload, button) {
        var wall = document.getElementById('dedicationsWall');
        if (!wall || !button) return;
        button.disabled = true;
        try {
            var body = new URLSearchParams(payload);
            var res = await fetch(url, {
                method: 'POST', credentials: 'same-origin', redirect: 'manual',
                headers: { 'RequestVerificationToken': token(wall), 'Content-Type': 'application/x-www-form-urlencoded' },
                body: body.toString()
            });
            if (handleSessionExpiry(res)) return;
            var response = await res.json();
            if (!res.ok || !response.ok) throw new Error(response.message || 'Unable to update this note.');
            announce(response.message || 'Dedication updated.');
            var activeReader = button.closest('dialog');
            if (activeReader) activeReader.close();
            await loadWall();
        } catch (error) {
            announce(error.message || 'Unable to update this note.');
        } finally {
            button.disabled = false;
        }
    }

    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (!(form instanceof HTMLFormElement) || form.id !== 'dedicationForm') return;
        e.preventDefault();

        var errorEl = document.getElementById('dedicationError');
        var submitBtn = form.querySelector('button[type="submit"]');
        if (form.dataset.submitting === 'true') return;
        form.dataset.submitting = 'true';
        var canSubmit = submitBtn && !submitBtn.disabled;
        if (submitBtn) submitBtn.disabled = true;
        if (errorEl) { errorEl.hidden = true; errorEl.textContent = ''; }

        fetch(form.action, {
            method: 'POST',
            credentials: 'same-origin',
            redirect: 'manual',
            headers: { 'RequestVerificationToken': token(form) },
            body: new FormData(form)
        })
            .then(function (res) {
                if (handleSessionExpiry(res)) return null;
                if (!res.ok) {
                    return res.json().catch(function () { return {}; }).then(function (data) {
                        var error = new Error(data.message || 'Could not post that right now.');
                        error.userMessage = true;
                        throw error;
                    });
                }
                return res.json();
            })
            .then(function (data) {
                if (!data) return;
                if (data.ok) {
                    var dialog = document.getElementById('dedicationComposer');
                    if (dialog) dialog.close();
                    form.reset();
                    var counter = document.getElementById('dedicationCounter');
                    if (counter) counter.textContent = '0 / 140';
                    if (errorEl) { errorEl.hidden = true; errorEl.textContent = ''; }
                    activeFilter = 'mine';
                    boardPage = 1;
                    boardSearch = '';
                    loadWall();
                    announce('Dedication saved.');
                } else if (errorEl) {
                    errorEl.textContent = data.message || 'Something went wrong.';
                    errorEl.hidden = false;
                }
            })
            .catch(function (error) {
                if (errorEl) {
                    errorEl.textContent = error && error.userMessage
                        ? error.message
                        : 'Could not post that right now.';
                    errorEl.hidden = false;
                }
            })
            .finally(function () {
                form.dataset.submitting = 'false';
                if (submitBtn) submitBtn.disabled = !canSubmit;
            });
    });
})();
