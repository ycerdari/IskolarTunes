// Isko Express | Sky Ride
// The persistent player owns playback and the queue. The scene follows its media clock.
(() => {
    'use strict';
    const listener = document.getElementById('itPersistentPlayer')?.dataset.listener;
    const sceneKey = listener && 'it-express-scene:' + listener;
    let scene;
    try { if (sceneKey) scene = localStorage.getItem(sceneKey); }
    catch { /* Storage may be disabled. Keep changes across partial navigation. */ }
    let dispose = () => {};

    // Rainy Semester. Both layers share the jeep's playback clock and stop at the road.
    function makeRain(marker, sky, stage) {
        if (!marker) return null;
        const back = document.createElement('canvas').getContext('2d');
        const front = document.createElement('canvas').getContext('2d');
        const brush = document.createElement('canvas');
        brush.width = 48;
        brush.height = 96;
        const ink = brush.getContext('2d');
        if (!back || !front || !ink) return null;

        for (const ctx of [back, front]) {
            const canvas = ctx.canvas;
            canvas.setAttribute('aria-hidden', 'true');
            canvas.style.cssText = 'position:absolute;left:0;top:0;width:100%;pointer-events:none';
        }
        // Replace the striped CSS layer only while this scene is selected.
        marker.replaceWith(back.canvas);
        front.canvas.style.zIndex = '3';
        stage.append(front.canvas);

        let width = 0, height = 0, scale = 0, time = 0;
        const drops = [];
        const range = (a, b) => a + Math.random() * (b - a);
        const wrap = (x, period) => x - period * Math.floor(x / period);
        const circle = 2 * Math.PI;
        const arcs = [[1.2, -1], [1.65, .5], [1.07, 1]];

        // Draw each colour once. Scaling these three small sprites avoids rebuilding
        // hundreds of gradients and droplet paths on every playback frame.
        function trail(x, rgb, tip) {
            const g = ink.createLinearGradient(0, 0, 0, 80);
            g.addColorStop(0, 'rgba(' + rgb + ',0)');
            g.addColorStop(.64, 'rgba(' + rgb + ',.54)');
            g.addColorStop(1, 'rgba(' + rgb + ',.80)');
            ink.fillStyle = g;
            ink.fillRect(x + 4, 0, 8, 80);
            ink.fillStyle = tip;
            ink.beginPath();
            ink.ellipse(x + 8, 80, 4.3, 8, 0, 0, circle);
            ink.fill();
        }
        trail(0, '193,222,255', '#e2f3ff');
        trail(16, '244,241,229', '#f8f4ee');
        trail(32, '255,239,199', '#fff6d7');

        function restart(drop, initial) {
            drop.x = range(0, width);
            drop.y = initial ? range(0, drop.ground) : range(-32, -1);
            drop.slope = range(.165, .31);
            drop.splash = Math.random() < drop.chance ? range(.135, .257) : 0;
        }
        function layer(depth, count, speed, length, weight, opacity, chance) {
            const density = Math.min(1.75, width * height / (1298 * 201));
            for (let i = 0; i < Math.round(count * density); ++i) {
                const drop = {
                    depth, speed: range(...speed), length: range(...length),
                    weight: range(...weight), opacity: range(...opacity),
                    ground: depth === 0 ? range(.68 * height, height - 13) : height - range(3, 12),
                    chance, phase: range(0, circle)
                };
                restart(drop, true);
                drops.push(drop);
            }
        }
        function resize() {
            const w = sky.clientWidth, h = sky.clientHeight;
            const ratio = Math.min(2, window.devicePixelRatio || 1);
            if (w === width && h === height && scale === ratio) return;
            width = w;
            height = h;
            scale = ratio;
            for (const ctx of [back, front]) {
                ctx.canvas.width = Math.round(width * scale);
                ctx.canvas.height = Math.round(height * scale);
                ctx.canvas.style.height = height + 'px';
                ctx.lineCap = 'round';
                ctx.imageSmoothingQuality = 'medium';
            }
            drops.length = 0;
            if (!width || !height) return;
            // Distant drizzle, street-level rain, and occasional drops passing the jeep.
            layer(0, 350, [160, 270], [2, 5.6], [.58, .95], [.22, .39], 0);
            layer(1, 270, [305, 465], [5.2, 11.5], [.72, 1.14], [.35, .63], .185);
            layer(2, 78, [490, 690], [10, 18.5], [.94, 1.51], [.34, .61], .52);
        }
        function glow(x, y, w, h, color, alpha) {
            back.setTransform(scale * w, 0, 0, scale * h, scale * x, scale * y);
            const g = back.createRadialGradient(0, 0, 0, 0, 0, 1);
            g.addColorStop(0, color);
            g.addColorStop(.32, color + '9a');
            g.addColorStop(1, color + '00');
            back.fillStyle = g;
            back.globalAlpha = alpha;
            back.fillRect(-1, -1, 2, 2);
        }
        function reflections(lamp) {
            for (let x = lamp; x < width + 48; x += 320) {
                glow(x, height - 93, 42, 37, '#ffb646', .10);
                glow(x, height - 8, 45, 5, '#ffb25a', .18);
                back.setTransform(scale, 0, 0, scale, 0, 0);
                back.fillStyle = '#ffdb8b';
                for (let j = 0; j < 6; ++j) {
                    const w = 5 + 7 * Math.sin(j * 3.7 + time * 1.3) ** 2;
                    back.globalAlpha = .14 + .11 * Math.sin(time * 6 + 2.3 * j);
                    back.fillRect(x + 9 * Math.cos(j * 24 + time * .8) - w / 2,
                        height - 10.3 + j * 1.61, w, .73);
                }
            }
        }
        function splash(ctx, x, y, age, size, lit) {
            const fade = 1 - age;
            ctx.setTransform(scale, 0, 0, scale, 0, 0);
            ctx.globalAlpha = fade * .45;
            ctx.strokeStyle = lit > .28 ? '#ffe6ac' : '#bfddff';
            ctx.lineWidth = .72;
            ctx.beginPath();
            ctx.ellipse(x, y, .5 + (1 - fade * fade) * 7 * size, .18 + age * .88, 0, 0, circle);
            ctx.stroke();
            ctx.globalAlpha = fade * (.59 + .2 * lit);
            ctx.lineWidth = .86 * size;
            ctx.beginPath();
            for (let j = 0; j < 3; ++j) {
                const u = age * arcs[j][0];
                if (u > 1) continue;
                const vx = arcs[j][1] * 5 * size;
                const px = x + vx * u, py = y - 4 * u * (1 - u) * (j === 1 ? 3 : 5) * size;
                ctx.moveTo(px, py);
                ctx.lineTo(px - vx * .08, py + .8 * (1 - 2 * u));
            }
            ctx.stroke();
        }
        function spray(center, jeepWidth) {
            // Wheel centres and contact height come from the coach's 156 x 72 viewBox.
            const unit = jeepWidth / 156;
            front.setTransform(scale, 0, 0, scale, 0, 0);
            front.strokeStyle = '#d3e4fc';
            for (const offset of [-48, 41]) {
                const wheel = center + unit * offset;
                for (let i = 0; i < 14; ++i) {
                    const age = wrap(time * 5.4 + i * .618, 1);
                    const size = Math.sin(i * 18.3) ** 2;
                    const x = wheel - unit * (5 + (10 + 17 * size) * age);
                    const y = height - 3 - unit * (3 + (2 + 4 * size) * 4 * age * (1 - age));
                    front.globalAlpha = .43 * (1 - age);
                    front.lineWidth = .62 + .42 * size;
                    front.beginPath();
                    front.moveTo(x, y);
                    front.lineTo(x + 1.15, y + (.5 - age) * 1.4);
                    front.stroke();
                }
            }
        }
        function draw(delta, distance, shift, center, jeepWidth) {
            if (!width || !height) return;
            time += delta;
            for (const ctx of [back, front]) {
                ctx.resetTransform();
                ctx.clearRect(0, 0, ctx.canvas.width, ctx.canvas.height);
            }
            // streetlamps.svg repeats every 320px, with its bulb at (85, 19).
            const lamp = 85 - wrap(distance * .55, 320);
            reflections(lamp);
            const wind = 4.74 * Math.cos(.79 * time + 1.1) + 5.71 * Math.cos(2.04 * time - .7);
            for (const d of drops) {
                const slope = d.slope - (wind + 2.64 * Math.cos(2.4 * time + d.phase)) / d.speed;
                const fall = d.speed * delta;
                d.y += fall;
                if (d.y >= d.ground + d.speed * d.splash) {
                    restart(d, false);
                    continue;
                }
                const impact = d.y >= d.ground;
                d.x = wrap(d.x - (impact ? shift : slope * fall), width);
                if (d.y < 0) continue;
                const dx = wrap(d.x - lamp + 160, 320) - 160;
                const dy = Math.min(d.y, d.ground) - height + 93;
                const cone = 27 + Math.max(0, dy) * .30;
                const lit = Math.exp(-dx * dx / (cone * cone) - dy * dy / (dy < 0 ? 405 : 5500));
                const ctx = d.depth === 2 ? front : back;
                if (impact) {
                    const age = (d.y - d.ground) / (d.speed * d.splash);
                    splash(ctx, d.x, d.ground, age, d.depth === 1 ? .76 : 1, lit);
                    continue;
                }
                let opacity = d.opacity * Math.min(1, d.y / 30);
                if (d.depth === 0) opacity *= Math.min(1, (d.ground - d.y) / 35);
                if (d.depth === 2 && Math.abs(d.x - center) < jeepWidth / 2 &&
                    d.y > height - jeepWidth * 72 / 156 - 3) opacity *= .55;
                const w = d.weight * scale, len = d.length * scale;
                ctx.setTransform(w, 0, -slope * len, len, d.x * scale, d.y * scale);
                ctx.globalAlpha = Math.min(.98, opacity * (1.3 + lit * 1.14));
                const tint = lit > .48 ? 32 : lit > .15 ? 16 : 0;
                ctx.drawImage(brush, tint, 0, 16, 96, -1, -1, 2, 1.2);
            }
            if (delta > 0 && jeepWidth) spray(center, jeepWidth);
        }
        function remove() {
            front.canvas.remove();
            back.canvas.replaceWith(marker);
        }
        return { resize, draw, remove };
    }

    function ride(root, player) {
        const template = root.querySelector('#auCoach');
        const picker = root.querySelector('#auScene');
        const options = Array.from(picker?.querySelectorAll('input[name="expressScene"]') || []);
        const stage = root.querySelector('.au-stage');
        const sky = root.querySelector('.au-horizon');
        if (!template?.content || !options.length || !stage || !sky) return () => {};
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

        let rain = null, jeepWidth = 0, railStart = 0;

        function canMove() {
            return !stopped && visible && holder && !document.hidden && !media.matches &&
                !document.documentElement.hasAttribute('data-it-rmot') && player.getPlaybackFlow() === 'playing';
        }
        function measure() {
            jeepWidth = holder?.offsetWidth || 0;
            radius = jeepWidth * 12 / 156;
            span = fill?.parentElement.offsetWidth || 0;
            railStart = (sky.clientWidth - span) / 2;
            previousWidth = (parseFloat(fill?.style.width) || 0) * span / 100;
            if (rain) {
                rain.resize();
                drawRain(0, 0);
            }
            last = null;
        }
        // Do not force a layout read after changing the progress width. Both
        // the jeep and the spray use the same position on the measured rail.
        function drawRain(delta, shift, travel = (parseFloat(fill?.style.width) || 0) * span / 100) {
            rain.draw(delta, distance, shift, railStart + travel, jeepWidth);
        }
        function paint() {
            frame = 0;
            if (!canMove()) return;
            // No synthetic clock. Elapsed media drives each layer even at non-default playback speeds.
            const now = player.getPlaybackPosition();
            const delta = last && now.trackId === last.trackId ? now.seconds - last.seconds : 0;
            // A fixed CSS glide finishes before the next timeupdate. Instead,
            // sample the exact leg progress on each visible frame, including seeks.
            const progress = now.journeyProgress;
            if (Number.isFinite(progress)) fill.style.width = (100 * progress) + '%';
            const width = Number.isFinite(progress) ? progress * span : (parseFloat(fill.style.width) || 0) * span / 100;
            last = now;
            if (radius && now.duration > 0 && delta > 0 && delta <= .65) {
                ramp = Math.min(1, ramp + delta / .6);
                const shift = delta * 54 * ramp;
                distance += shift;
                if (rain) drawRain(delta, shift, width);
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
                if (rain && frame && !stopped && !document.hidden && visible) drawRain(0, 0);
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
        function choose(option) {
            scene = option.value;
            option.checked = true;
            root.dataset.scene = scene;
            if (scene === 'rain' && !rain) {
                rain = makeRain(root.querySelector('.au-rain'), sky, stage);
                if (rain) {
                    rain.resize();
                    drawRain(0, 0);
                }
            } else if (scene !== 'rain' && rain) {
                rain.remove();
                rain = null;
            }
        }
        function changeScene(event) {
            if (!event.target.matches('input[name="expressScene"]:checked')) return;
            root.classList.add('au-animate-sky');
            choose(event.target);
            try { if (sceneKey) localStorage.setItem(sceneKey, scene); }
            catch { /* The in-memory selection is still available. */ }
        }
        // Restore a known option immediately, including after a partial page swap.
        root.classList.remove('au-animate-sky');
        choose(options.find(option => option.value === scene) ||
            options.find(option => option.defaultChecked) || options[0]);
        picker.hidden = false;
        picker.addEventListener('change', changeScene);
        const resize = window.ResizeObserver && new ResizeObserver(measure);
        resize?.observe(stage);
        resize?.observe(sky);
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
            rain?.remove();
            rain = null;
            resize?.disconnect();
            viewport?.disconnect();
            picker.removeEventListener('change', changeScene);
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
