(() => {
    const layer = document.querySelector('.ac-entry-photos');
    const button = document.querySelector('.ac-entry-motion');
    if (!layer || !button || layer.dataset.started) return;
    layer.dataset.started = 'true';

    const photos = JSON.parse(layer.dataset.photos);
    const motion = window.matchMedia('(prefers-reduced-motion: reduce)');
    const interval = 15_000;
    const fades = ['cross', 'soft', 'warm', 'muted'];
    let index = 0;
    let transition = 0;
    let paused = false;
    let timer = null;
    let deadline;
    let remaining = interval;
    let pending = false;
    let upcoming;

    function reduced() {
        return motion.matches || document.documentElement.hasAttribute('data-it-rmot');
    }

    function canPlay() {
        return photos.length > 1 && !paused && !document.hidden && !reduced();
    }

    function schedule() {
        button.hidden = !layer.firstChild || photos.length < 2 || reduced();
        if (!layer.firstChild || !canPlay()) {
            if (timer !== null) {
                clearTimeout(timer);
                timer = null;
                remaining = Math.max(0, deadline - performance.now());
            }
            return;
        }
        // Other preference changes must not restart the current countdown.
        if (timer !== null) return;
        deadline = performance.now() + remaining;
        timer = setTimeout(() => {
            timer = null;
            remaining = 0;
            advance();
        }, remaining);
        prepare();
    }

    function advance() {
        if (!upcoming) return;
        if (layer.firstChild) {
            if (!canPlay()) return;
            upcoming.dataset.fade = fades[transition];
            transition = (transition + 1) % fades.length;
        }
        // Keep an opaque photo underneath the incoming fade.
        if (layer.childElementCount === 2) layer.firstElementChild.remove();
        layer.append(upcoming);
        upcoming = null;
        index = (index + 1) % photos.length;
        remaining = interval;
        schedule();
    }

    function prepare() {
        if (pending || upcoming || !photos.length) return;
        pending = true;
        const image = new Image();
        image.alt = '';

        // A stalled download must not trap the slideshow on a single frame.
        const timeout = setTimeout(() => finish(false), 10_000);
        function finish(loaded) {
            if (!image.onload) return;
            clearTimeout(timeout);
            image.onload = image.onerror = null;
            pending = false;
            if (loaded) {
                upcoming = image;
                if (!layer.firstChild || (remaining === 0 && timer === null)) advance();
                return;
            }
            image.removeAttribute('src');
            photos.splice(index, 1);
            if (index === photos.length) index = 0;
            if (!layer.firstChild || canPlay()) prepare();
            else schedule();
        }
        image.onload = () => {
            if (image.decode) image.decode().then(() => finish(true), () => finish(false));
            else finish(true);
        };
        image.onerror = () => finish(false);
        image.src = photos[index];
    }

    button.addEventListener('click', () => {
        paused = !paused;
        button.classList.toggle('is-paused', paused);
        button.setAttribute('aria-label', paused ? 'Play slideshow' : 'Pause slideshow');
        schedule();
    });
    motion.addEventListener('change', schedule);
    document.addEventListener('visibilitychange', schedule);
    window.addEventListener('it-prefs', schedule);
    prepare();
})();
