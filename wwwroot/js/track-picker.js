(() => {
    if (!window.customElements || customElements.get('it-song-picker')) return;

    class SongPicker extends HTMLElement {
        connectedCallback() {
            // A partial navigation can reconnect a cached form.
            if (this.select) {
                if (this.pinned && this.panel.open) this.load(1);
                return;
            }
            this.select = this.querySelector('select');
            if (!this.select) return;
            this.panel = this.querySelector('details');
            this.trigger = this.querySelector('summary');
            this.label = this.trigger.getAttribute('aria-label');
            this.search = this.querySelector('input');
            this.results = this.querySelector('.tp-results');
            this.status = this.querySelector('[role=status]');
            this.prev = this.querySelector('[data-step="-1"]');
            this.next = this.querySelector('[data-step="1"]');
            this.initial = Array.from(this.select.options).filter(o => o.value).map(o => ({
                id: Number(o.value), title: o.dataset.title, artistName: o.dataset.artist, hasCover: o.dataset.cover === '1'
            }));
            this.pinned = Boolean(this.select.value);
            this.render(this.initial, 1, this.dataset.more === '1');
            this.refresh();
            this.select.addEventListener('change', () => this.refresh());
            this.select.addEventListener('invalid', e => {
                e.preventDefault();
                this.panel.open = true;
                this.search.focus();
                this.status.textContent = 'Choose a song first.';
            });
            this.panel.addEventListener('toggle', () => {
                if (!this.panel.open) return;
                this.search.focus({preventScroll: true});
                // Edited notes can pin a selection from a later page. Use normal ordering for browsing.
                if (this.pinned) {
                    this.pinned = false;
                    this.load(1);
                }
            });
            this.prev.onclick = () => this.load(this.page - 1);
            this.next.onclick = () => this.load(this.page + 1);
            this.search.addEventListener('input', () => {
                this.cancel();
                this.pending();
                this.timer = setTimeout(() => this.load(1), 250);
            });
            this.addEventListener('keydown', e => this.navigate(e));
            this.select.form?.addEventListener('reset', () => {
                this.cancel();
                this.panel.open = false;
                queueMicrotask(() => {
                    this.pinned = Boolean(this.select.value);
                    this.render(this.initial, 1, this.dataset.more === '1');
                    this.refresh();
                });
            });
            this.panel.hidden = false;
            this.select.hidden = true;
        }

        disconnectedCallback() {
            if (this.results?.hasAttribute('aria-busy')) this.pinned = true;
            this.cancel();
        }
        cancel() {
            clearTimeout(this.timer);
            this.request?.abort();
        }
        pending() {
            this.status.textContent = 'Finding songs…';
            this.results.replaceChildren();
            this.results.setAttribute('aria-busy', 'true');
            this.prev.disabled = this.next.disabled = true;
        }
        async load(page) {
            this.cancel();
            this.pending();
            const request = this.request = new AbortController();
            const url = new URL(this.dataset.url, document.baseURI);
            url.searchParams.set('search', this.search.value.trim());
            url.searchParams.set('page', page);
            try {
                const response = await fetch(url.href, { signal: request.signal, credentials: 'same-origin',
                    redirect: 'manual', cache: 'no-store' });
                if (request.signal.aborted || window.itCheckSessionExpired?.(response)) return;
                if (!response.ok) throw new Error();
                const data = await response.json();
                if (!request.signal.aborted) this.render(data.tracks, page, data.more);
            } catch {
                if (request.signal.aborted) return;
                this.status.textContent = 'Songs unavailable.';
                const retry = document.createElement('button');
                retry.type = 'button';
                retry.textContent = 'Try again';
                retry.onclick = () => this.load(page);
                this.results.replaceChildren(retry);
            } finally {
                if (!request.signal.aborted) this.results.removeAttribute('aria-busy');
            }
        }
        describe(container, song) {
            const art = document.createElement('span');
            art.className = 'tp-art';
            art.setAttribute('aria-hidden', 'true');
            art.textContent = '♫';
            if (song?.hasCover) {
                const image = new Image();
                image.alt = '';
                image.loading = 'lazy';
                image.onerror = () => image.remove();
                image.src = this.dataset.cover + song.id;
                art.append(image);
            }
            const text = document.createElement('span');
            text.className = 'tp-text';
            const title = document.createElement('strong');
            title.textContent = song?.title || 'Choose a song';
            const artist = document.createElement('small');
            artist.textContent = song?.artistName || 'Search by title or artist';
            text.append(title, artist);
            container.replaceChildren(art, text);
        }
        refresh() {
            const option = this.select.selectedOptions[0];
            this.trigger.setAttribute('aria-label', this.label + ': ' + (option?.text || 'Choose a song'));
            this.describe(this.querySelector('[data-choice]'), option?.value ? {
                id: option.value, title: option.dataset.title, artistName: option.dataset.artist,
                hasCover: option.dataset.cover === '1'
            } : null);
            for (const button of this.results.querySelectorAll('[data-song]'))
                button.setAttribute('aria-pressed', String(button.dataset.song === this.select.value));
        }
        choose(song) {
            const id = String(song.id);
            let option = Array.from(this.select.options).find(o => o.value === id);
            if (!option) {
                this.select.querySelector('[data-extra]')?.remove();
                option = new Option(song.title + ' · ' + song.artistName, id);
                Object.assign(option.dataset, {extra:'1', title:song.title, artist:song.artistName, cover:song.hasCover ? '1' : '0'});
                this.select.add(option);
            }
            this.select.value = id;
            this.select.dispatchEvent(new Event('change', {bubbles:true}));
            this.panel.open = false;
            this.trigger.focus();
        }
        render(songs, page, more) {
            this.page = page;
            this.prev.disabled = page === 1;
            this.next.disabled = !more;
            this.status.textContent = songs.length ? 'Page ' + page + ' · ' + songs.length + (songs.length === 1 ? ' song' : ' songs') : 'No songs found';
            this.results.removeAttribute('aria-busy');
            this.results.replaceChildren(...songs.map(song => {
                const button = document.createElement('button');
                button.type = 'button';
                button.dataset.song = song.id;
                button.setAttribute('aria-pressed', String(String(song.id) === this.select.value));
                this.describe(button, song);
                button.onclick = () => this.choose(song);
                return button;
            }));
            this.results.scrollTop = 0;
        }
        navigate(e) {
            if (!this.panel.open || e.isComposing) return;
            if (e.key === 'Escape') {
                e.preventDefault();
                e.stopPropagation();
                this.panel.open = false;
                this.trigger.focus();
            } else if (e.target === this.search && e.key === 'Enter') {
                e.preventDefault();
                this.load(1);
            } else if ((e.target === this.search || this.results.contains(e.target)) &&
                (e.key === 'ArrowDown' || e.key === 'ArrowUp')) {
                e.preventDefault();
                const rows = Array.from(this.results.querySelectorAll('button'));
                const index = rows.indexOf(e.target) + (e.key === 'ArrowDown' ? 1 : -1);
                (index < 0 ? this.search : rows[Math.min(index, rows.length - 1)])?.focus();
            }
        }
    }
    customElements.define('it-song-picker', SongPicker);
})();
