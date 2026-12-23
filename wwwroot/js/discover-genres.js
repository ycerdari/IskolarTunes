// The page script is loaded once. Each partial navigation replaces the grid.
(() => {
    'use strict';
    const reduced = window.matchMedia('(prefers-reduced-motion: reduce)');
    const skipMotion = () => reduced.matches || document.documentElement.hasAttribute('data-it-rmot');
    const clamp = value => Math.max(0, Math.min(1, value));
    const ease = t => t * t * (3 - 2 * t);
    const stagger = 80, duration = 415;

    function attach(button, panel) {
        const cards = Array.from(panel.querySelectorAll('.it-genre'));
        if (!cards.length) return;
        const total = duration + (cards.length - 1) * stagger;
        let open = false, time = 0, last = 0, frame = 0;

        function settle() {
            cancelAnimationFrame(frame);
            frame = 0;
            time = open ? total : 0;
            panel.hidden = !open;
            panel.inert = false;
            panel.style.height = '';
            for (const card of cards) {
                card.style.transform = '';
                card.style.opacity = '';
                card.style.zIndex = '';
            }
        }

        function tick(now) {
            // Reversing keeps the current playhead, including each tile's delay.
            time += Math.max(0, now - last) * (open ? 1 : -1.28);
            last = now;
            if ((open ? time >= total : time <= 0) || skipMotion() || !panel.isConnected) {
                settle();
                return;
            }

            // Measure in local CSS pixels so text zoom, wrapping and column changes
            // still move the following sections by exactly the height of each row.
            const tops = cards.map(card => card.offsetTop);
            const heights = cards.map(card => card.offsetHeight + tops[0]);
            let height = 0;
            cards.forEach((card, i) => {
                const elapsed = time - i * stagger;
                const t = clamp(elapsed / duration);
                const fall = clamp(t / .59);
                const drop = fall * fall * (2.35 - 1.35 * fall);
                const landing = clamp((t - .59) / .41);
                const bounce = Math.sin(landing * Math.PI * 2.8) * (1 - landing) ** 2;
                const y = heights[i] * (drop - 1 + .074 * bounce);
                const angle = (i % 2 ? -1 : 1) * (2.6 * (1 - drop) - 1.45 * bounce);
                const scale = .942 + .058 * drop;

                if (tops[i] !== tops[i - 1]) {
                    height += heights[i] * ease(clamp(elapsed / 260));
                }
                card.style.opacity = String(ease(clamp(t / .345)));
                card.style.transform = `translateY(${y}px) rotate(${angle}deg) scale(${scale})`;
            });
            panel.style.height = height + 'px';
            frame = requestAnimationFrame(tick);
        }

        button.addEventListener('click', () => {
            open = !open;
            button.setAttribute('aria-expanded', String(open));
            if (skipMotion()) return settle();
            if (frame) return;
            panel.hidden = false;
            panel.inert = true;
            cards.forEach((card, i) => { card.style.zIndex = String(cards.length - i); });
            last = performance.now();
            tick(last);
        });
    }

    function mount() {
        const button = document.querySelector('.ac-cinema .it-genre-toggle');
        if (!button || button.dataset.genreBound) return;
        const panel = document.getElementById(button.getAttribute('aria-controls'));
        if (!panel) return;
        button.dataset.genreBound = 'true';
        attach(button, panel);
    }
    window.addEventListener('it:init-page', mount);
    if (document.currentScript?.dataset.partialPage !== 'true') mount();
})();
