// The persistent player owns playback, the progress rail and the queue. This module only paints scenery.
(() => {
    'use strict';
    let scene = 'sunset';
    let dispose = () => {};

    function ride(root, player) {
        const template = root.querySelector('#auCoach');
        const select = root.querySelector('#auScene');
        const stage = root.querySelector('.au-stage');
        const sky = root.querySelector('.au-horizon');
        if (!template?.content || !select || !stage || !sky) return () => {};
        const coach = template.content.firstElementChild.cloneNode(true);
        const media = matchMedia('(prefers-reduced-motion: reduce)');
        const wheels = coach.querySelectorAll('.au-wheel');
        const sparkle = coach.querySelector('.au-polish');
        const sheets = [
            ['.au-city', .1, 1360], ['.au-bridge', .25, 640],
            ['.au-lamps', .55, 320], ['.au-road', 1, 64]
        ].map(([name, speed, period]) => [sky.querySelector(name), speed, period]);
        let holder, fill, frame = 0, visible = !window.IntersectionObserver, radius = 0, span = 0;
        let distance = 0, spin = 0, last = null, ramp = 0, previousWidth = 0, stopped = false;

        function canMove() {
            return !stopped && visible && holder && !document.hidden && !media.matches &&
                !document.documentElement.hasAttribute('data-it-rmot') && player.getPlaybackFlow() === 'playing';
        }
        function measure() {
            radius = (holder?.offsetWidth || 0) * 12 / 156;
            span = fill?.parentElement.offsetWidth || 0;
            last = null;
        }
        function paint() {
            frame = 0;
            if (!canMove()) return;
            // No synthetic clock. Elapsed media drives each layer even at non-default playback speeds.
            const now = player.getPlaybackPosition();
            const delta = last && now.trackId === last.trackId ? now.seconds - last.seconds : 0;
            const width = (parseFloat(fill.style.width) || 0) * span / 100;
            last = now;
            if (radius && now.duration > 0 && delta > 0 && delta <= .65) {
                ramp = Math.min(1, ramp + delta / .6);
                const shift = delta * 54 * ramp;
                distance += shift;
                const advance = Math.max(0, Math.min(span * delta / now.duration, width - previousWidth));
                spin = (spin + (shift + advance) / radius) % (2 * Math.PI);
                for (const [sheet, speed, period] of sheets)
                    sheet.style.transform = 'translate3d(' + (-(distance * speed % period)) + 'px,0,0)';
                for (const wheel of wheels) wheel.style.transform = 'rotate(' + spin + 'rad)';
                sparkle.style.transform = 'translateX(' + (distance * .55 % 320) + 'px)';
            }
            previousWidth = width;
            frame = requestAnimationFrame(paint);
        }
        function synchronize() {
            const moving = canMove();
            root.classList.toggle('au-in-motion', !!moving);
            if (moving && !frame) frame = requestAnimationFrame(paint);
            if (!moving) {
                if (frame) cancelAnimationFrame(frame);
                frame = 0;
                last = null;
                ramp = 0;
            }
        }
        function place() {
            const newHolder = root.querySelector('.it-jeep');
            if (holder !== newHolder) {
                holder = newHolder;
                fill = holder?.parentElement;
                if (holder) holder.append(coach);
                measure();
            }
            synchronize();
        }
        function choose() {
            scene = select.value;
            root.dataset.scene = scene;
        }
        select.parentElement.hidden = false;
        select.value = scene;
        choose();
        select.addEventListener('change', choose);
        const resize = window.ResizeObserver && new ResizeObserver(measure);
        resize?.observe(stage);
        const viewport = window.IntersectionObserver && new IntersectionObserver(entries => {
            visible = entries[entries.length - 1].isIntersecting;
            synchronize();
        });
        viewport?.observe(stage);
        const events = [
            [media, 'change', synchronize], [document, 'visibilitychange', synchronize],
            [window, 'it-prefs', synchronize], [window, 'player:changed', place],
            [window, 'player:flow', synchronize], [window, 'resize', measure]
        ];
        events.forEach(([target, type, listener]) => target.addEventListener(type, listener));
        place();
        return () => {
            stopped = true;
            synchronize();
            resize?.disconnect();
            viewport?.disconnect();
            select.removeEventListener('change', choose);
            events.forEach(([target, type, listener]) => target.removeEventListener(type, listener));
        };
    }

    function mount() {
        dispose();
        const root = document.getElementById('iskoExpress');
        dispose = root && window.itPlayer ? ride(root, window.itPlayer) : () => {};
    }
    window.addEventListener('it:before-swap', () => { dispose(); dispose = () => {}; });
    window.addEventListener('it:init-page', mount);
})();
