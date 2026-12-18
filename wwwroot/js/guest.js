// All catalogue data and URLs come from encoded Razor markup. Only approved
// excerpts and the original public samples may be loaded into this player.
(() => {
    'use strict';
    const $ = (s, root = document) => root.querySelector(s);
    const all = (s, root = document) => Array.from(root.querySelectorAll(s));
    const body = document.body;
    const audio = $('#audio'), booth = $('#booth'), scrub = $('#scrub');
    const dialog = $('#explore'), panel = $('.dialogBody');
    const sampler = body.dataset.sampler === 'yes';
    const loginLink = $('.unlock a'), defaultLogin = loginLink.href;
    const items = () => all('#songs .song');
    const playable = () => items().filter(c => c.dataset.src);
    const title = card => $('[data-title]', card).textContent;
    const artist = card => $('.artist-link', card).textContent;
    const icon = (element, name) => { element.className = 'i-' + name; };
    let current = null, sourceFocus = null, unavailable = false, filterRequest, messageTimeout;

    // Navigation, signup copy and the mobile player can wrap at different widths.
    const footer = $('footer');
    const bars = new Map([[$('header'), '--guest-top'], [footer, '--guest-bottom'], [booth, '--guest-player']]);
    const barSizes = new ResizeObserver(entries => {
        for (const { target } of entries) {
            document.documentElement.style.setProperty(bars.get(target), target.getBoundingClientRect().height + 'px');
        }
    });
    for (const bar of bars.keys()) barSizes.observe(bar, { box: 'border-box' });

    function message(text) {
        clearTimeout(messageTimeout);
        $('#status').textContent = text;
        messageTimeout = setTimeout(() => { $('#status').textContent = ''; }, 4000);
    }

    // A revoked image must leave usable cover artwork or initials behind.
    function fallback(img) {
        if (img.matches?.('.cover img, .face img, .sleeve img')) img.remove();
    }
    document.addEventListener('error', event => fallback(event.target), true);
    all('img').filter(img => img.complete && !img.naturalWidth).forEach(fallback);

    function update() {
        const playing = !audio.paused && !audio.ended && !unavailable;
        const clips = playable();
        for (const card of clips) {
            const active = current?.dataset.track === card.dataset.track;
            const pause = playing && active;
            card.classList.toggle('starter', card === clips[0]);
            card.classList.toggle('chosen', active);
            const button = $('[data-listen]', card);
            button.setAttribute('aria-label', (pause ? 'Pause ' : 'Preview ') + title(card) + ' by ' + artist(card));
            icon($('.overlay i', card), pause ? 'pause' : 'play');
        }
        $('#prev').disabled = $('#next').disabled = !clips.length ||
            (clips.length === 1 && clips[0].dataset.track === current?.dataset.track);
        icon($('#toggle i'), playing ? 'pause' : 'play');
        $('#toggle').setAttribute('aria-label', playing ? 'Pause preview' : unavailable ? 'Retry preview' : 'Play preview');
        $('#now').textContent = unavailable ? 'Audio unavailable' : audio.ended ? 'Preview ended' :
            playing ? 'Now previewing' : 'Preview paused';
    }

    function clock(seconds) {
        const t = Math.max(0, Math.floor(seconds));
        return Math.floor(t / 60) + ':' + String(t % 60).padStart(2, '0');
    }
    function time() {
        const length = Number.isFinite(audio.duration) ? audio.duration : 0;
        const elapsed = Math.min(length, audio.currentTime || 0);
        scrub.disabled = !length || unavailable;
        scrub.max = $('progress').max = length || 1;
        scrub.value = $('progress').value = elapsed;
        scrub.setAttribute('aria-valuetext', clock(elapsed) + ' of ' + clock(length));
        $('#played').textContent = clock(elapsed);
        $('#duration').textContent = clock(Math.round(length));
    }

    // Project any cover onto the four corners of the sleeve in the record artwork.
    function pose() {
        const art = $('.sleeve'), w = art.offsetWidth, h = art.offsetHeight;
        if (!w || !h) return;
        const a = 23, b = 35, c = 274, d = 12, e = 266, f = 308, g = 13, k = 287;
        const dx = c-e, dy = d-f, ex = g-e, ey = k-f, ax = a-c+e-g, ay = b-d+f-k;
        const r = (ax*ey-ex*ay)/(dx*ey-ex*dy), s = (dx*ay-ax*dy)/(dx*ey-ex*dy);
        const m = [(c-a+c*r)/416,(d-b+d*r)*h/(315*w),0,r/w,(g-a+g*s)*w/(416*h),
            (k-b+k*s)/315,0,s/h,0,0,1,0,a*w/416,b*h/315,0,1];
        art.style.transform = 'matrix3d(' + m.join(',') + ')';
    }
    new ResizeObserver(pose).observe($('.turntable'));

    function failed() {
        if (!current || unavailable) return;
        unavailable = true;
        time();
        update();
        message('This preview is unavailable. Retry or choose a different track.');
    }
    function play() {
        if (unavailable) audio.load();
        if (audio.ended) audio.currentTime = 0;
        unavailable = false;
        const src = audio.src;
        audio.play().catch(error => {
            if (src === audio.src && error.name !== 'AbortError') failed();
        });
    }
    function toggle() {
        if (audio.paused || unavailable) play();
        else audio.pause();
    }
    function choose(card) {
        if (!card?.dataset.src) return;
        if (dialog.open) dialog.close();
        if (card.dataset.track === current?.dataset.track) return toggle();
        const first = !current;
        if (first) sourceFocus = document.activeElement;
        current = card;
        booth.hidden = false;
        body.classList.add('open');
        $('#trackName').textContent = $('#trackName').title = title(card);
        $('#byline').textContent = $('#byline').title = artist(card);
        loginLink.href = card.dataset.login || defaultLogin;

        const sleeve = $('.sleeve'), cover = $('.cover', card);
        sleeve.className = 'sleeve ' + Array.from(cover.classList).find(c => c.startsWith('art-'));
        sleeve.replaceChildren();
        const image = $('img', cover);
        if (image) sleeve.append(image.cloneNode());
        sleeve.hidden = !image && cover.classList.contains('art-0');
        pose();

        audio.src = card.dataset.src;
        unavailable = false;
        time();
        play();
        update();
        const row = $('#songs');
        const bounds = row.getBoundingClientRect(), selected = card.getBoundingClientRect();
        if (selected.right > bounds.right + 1) row.scrollLeft += selected.right - bounds.right;
        if (selected.left < bounds.left) row.scrollLeft += selected.left - bounds.left;
        if (first && matchMedia('(min-width:951px)').matches) {
            const bottom = $('.transport').getBoundingClientRect().bottom;
            const available = footer.getBoundingClientRect().top;
            if (bottom > available - 10) window.scrollBy(0, bottom - available + 20);
        }
        if (first && sourceFocus?.matches(':focus-visible')) $('#toggle').focus({ preventScroll: true });
    }
    function stop() {
        if (!current) return;
        current = null;
        unavailable = false;
        audio.pause();
        audio.removeAttribute('src');
        audio.load();
        booth.hidden = true;
        body.classList.remove('open');
        $('#songs').scrollLeft = 0;
        update();
        const target = sourceFocus?.isConnected && !sourceFocus.closest('dialog') ? sourceFocus : $('#start');
        target?.focus({ preventScroll: true });
    }
    function skip(step) {
        const clips = playable();
        if (!clips.length) return;
        const i = clips.findIndex(c => c.dataset.track === current?.dataset.track);
        const index = i < 0 ? (step > 0 ? 0 : clips.length - 1) : (i + step + clips.length) % clips.length;
        choose(clips[index]);
    }

    for (const event of ['play', 'pause', 'ended']) audio.addEventListener(event, update);
    for (const event of ['timeupdate', 'loadedmetadata', 'durationchange', 'emptied']) audio.addEventListener(event, time);
    audio.addEventListener('error', () => { if (audio.error) failed(); });
    scrub.oninput = () => { audio.currentTime = Number(scrub.value); time(); };
    $('#next').onclick = () => skip(1);
    $('#prev').onclick = () => skip(-1);
    $('#toggle').onclick = toggle;
    $('#close').onclick = stop;
    document.addEventListener('keydown', event => {
        if (dialog.open || !current || event.target.matches('input[type=search]')) return;
        if (event.key === 'Escape') stop();
        if (event.code === 'Space' && event.target === body) {
            event.preventDefault();
            toggle();
        }
    });

    // Retain the player when a college changes. Re-query the whole eligible
    // catalogue so a college absent from the current six songs still works.
    async function filter(link) {
        filterRequest?.abort();
        const request = filterRequest = new AbortController();
        try {
            const response = await window.itRead(link.href, { signal: request.signal, cache: 'no-store' });
            if (!response.ok) throw new Error('College unavailable');
            const page = new DOMParser().parseFromString(await response.text(), 'text/html');
            if (request.signal.aborted) return;
            if (!$('#trending', page) || page.body.dataset.sampler !== body.dataset.sampler) {
                location.assign(link.href);
                return;
            }
            $('.shelves').replaceChildren(...$('.shelves', page).children);
            $('.heroButtons').replaceChildren(...$('.heroButtons', page).children);
            body.classList.add('browsing');
            history.replaceState(null, '', link.href);
            for (const selector of ['.login', '.signup', 'footer .pill'])
                $(selector).href = $(selector, page).href;
            update();
            $('#college [aria-current]')?.focus({ preventScroll: true });
            if (dialog.open) dialog.close();
            if (!current) $('#trending').scrollIntoView({ block: 'nearest' });
        } catch (error) {
            if (error.name !== 'AbortError') message('Could not load this college. Please retry.');
        }
    }

    // Sample names are not accounts. Use the local sampler dialog for them;
    // real artists, tracks and paged searches use their normal MVC routes.
    function samples(mode, id) {
        const search = mode === 'search', artists = mode === 'artists';
        $('#title').textContent = search ? 'Search' : artists ? 'Artists to discover' :
            mode === 'browse' ? 'Browse by college' : id ? artist(items().find(c => c.dataset.artistId === id)) : 'Tracks';
        panel.replaceChildren();
        const field = document.createElement('input');
        if (search) {
            field.className = 'searchInside';
            field.type = 'search';
            field.maxLength = 200;
            field.setAttribute('aria-label', 'Search sample tracks');
            field.value = $('#search input').value;
            panel.append(field);
        } else if (!id) panel.append($('#college .chips').cloneNode(true));
        const list = document.createElement('div');
        const note = document.createElement('p');
        note.className = 'sample-note';
        const full = document.createElement('a');
        full.textContent = search ? 'Search the full catalog' : 'Open the full catalog';
        note.append('Sample collection · ', full);
        panel.append(list, note);
        function render() {
            list.replaceChildren();
            const q = field.value.trim().toLowerCase();
            const url = new URL($('nav [data-list]').href);
            if (search && q) {
                url.href = $('#search').action;
                url.searchParams.set('q', field.value);
            }
            full.href = url.href;
            for (const card of items()) {
                if (id && card.dataset.artistId !== id) continue;
                if (q && ![title(card), artist(card), card.dataset.collegeName].join(' ').toLowerCase().includes(q)) continue;
                const button = document.createElement('button');
                button.className = 'trackLine';
                const portrait = all('#artists a').find(a => a.dataset.artist === card.dataset.artistId);
                const art = artists ? $('.face', portrait) : $('.cover', card);
                const tile = document.createElement('span');
                tile.className = art.className;
                const labels = document.createElement('span');
                const name = document.createElement('strong'), by = document.createElement('small');
                name.textContent = artists ? artist(card) : title(card);
                by.textContent = artists ? card.dataset.collegeName : artist(card) + ' · ' + card.dataset.collegeName;
                labels.append(name, by);
                const action = document.createElement('i');
                icon(action, artists ? 'up' : current === card && !audio.paused ? 'pause' : 'play');
                button.append(tile, labels, action);
                button.onclick = () => artists ? samples('artist', card.dataset.artistId) : choose(card);
                list.append(button);
            }
            if (!list.childElementCount) list.textContent = 'No matches. Try another song, artist or college.';
        }
        field.oninput = () => { $('#search input').value = field.value; render(); };
        render();
        if (!dialog.open) dialog.showModal();
        dialog.scrollTop = 0;
        if (search) field.focus();
    }
    $('#dismiss').onclick = () => dialog.close();
    dialog.addEventListener('click', event => {
        const r = dialog.getBoundingClientRect();
        if (event.target === dialog && (event.clientX < r.left || event.clientX > r.right ||
            event.clientY < r.top || event.clientY > r.bottom)) dialog.close();
    });
    $('#search').onsubmit = event => {
        if (!sampler) return;
        event.preventDefault();
        samples('search');
    };
    document.addEventListener('click', event => {
        if (event.defaultPrevented || event.button || event.shiftKey || event.ctrlKey || event.metaKey || event.altKey) return;
        const target = event.target.closest('a,button');
        if (!target) return;
        const card = target.closest('.song');
        if (target.id === 'start') {
            if (!current) choose(playable()[0]);
            else if (audio.paused && playable().some(c => c.dataset.track === current.dataset.track)) play();
            else skip(1);
        } else if (card?.dataset.src && (target.hasAttribute('data-listen') || (sampler && target.hasAttribute('data-title')))) {
            event.preventDefault();
            choose(card);
        } else if (target.hasAttribute('data-college')) {
            event.preventDefault();
            filter(target);
        } else if (sampler && target.matches('[data-artist],[data-list],[data-browse]')) {
            event.preventDefault();
            samples(target.dataset.list || (target.dataset.artist ? 'artist' : 'browse'), target.dataset.artist);
        }
    });
    update();
})();
