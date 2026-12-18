// Public profiles and releases are replaced during partial navigation.
(function () {
    'use strict';
    let page, sizeObserver, resizeFrame;
    function measure() {
        if (!page) return;
        const width = page.clientWidth;
        page.classList.toggle('edition-narrow', width < 760);
        page.classList.toggle('edition-small', width < 505);
        page.classList.toggle('edition-tiny', width < 280);
    }
    function current() {
        if (!page) return;
        const id = window.itPlayer?.getCurrentTrack()?.id;
        const selected = id == null ? '' : String(id);
        page.querySelectorAll('li [data-play]').forEach(button => {
            const row = button.closest('li');
            const active = button.dataset.play === selected;
            row.classList.toggle('edition-current', active);
            if (active) row.setAttribute('aria-current', 'true');
            else row.removeAttribute('aria-current');
        });
    }
    function dismiss(more, restore) {
        more.open = false;
        if (restore) more.querySelector('summary').focus({ preventScroll: true });
    }
    function init() {
        const next = document.querySelector('[data-artist-edition]');
        if (next === page) return;
        sizeObserver?.disconnect();
        if (resizeFrame) cancelAnimationFrame(resizeFrame);
        page = next;
        if (!page) return;
        measure();
        if (typeof ResizeObserver === 'function') {
            sizeObserver = new ResizeObserver(() => {
                cancelAnimationFrame(resizeFrame);
                resizeFrame = requestAnimationFrame(measure);
            });
            sizeObserver.observe(page);
        }
        page.querySelectorAll('img').forEach(image => {
            const failed = () => { image.hidden = true; };
            const loaded = () => { image.hidden = false; };
            image.addEventListener('error', failed, { once: true });
            image.addEventListener('load', loaded, { once: true });
            if (image.complete) image.naturalWidth ? loaded() : failed();
        });
        const expand = page.querySelector('[data-expand-songs]');
        if (expand && expand.previousElementSibling) {
            const extras = Array.from(expand.previousElementSibling.children).slice(5);
            function showAll(open) {
                extras.forEach(row => { row.hidden = !open; });
                expand.textContent = open ? 'Show less' : 'See more';
                expand.setAttribute('aria-expanded', String(open));
            }
            showAll(false);
            expand.hidden = false;
            expand.addEventListener('click', () => showAll(expand.getAttribute('aria-expanded') !== 'true'));
        }
        const more = page.querySelector('.edition-more');
        if (more) {
            more.addEventListener('keydown', event => {
                if (event.key !== 'Escape' || !more.open) return;
                event.preventDefault();
                event.stopPropagation();
                dismiss(more, true);
            });
        }
        current();
    }
    // Bulk commands are handled in document capture. Restore the trigger first
    // so any dialog they open returns focus to a visible control.
    window.addEventListener('click', event => {
        const more = page?.querySelector('.edition-more[open]');
        if (!more) return;
        if (!more.contains(event.target)) dismiss(more, false);
        else if (event.target.closest('button')) dismiss(more, true);
    }, true);
    window.addEventListener('it:init-page', init);
    window.addEventListener('player:changed', current);
    if (typeof ResizeObserver !== 'function') window.addEventListener('resize', measure);
    if (document.currentScript?.dataset.partialPage !== 'true') init();
})();
