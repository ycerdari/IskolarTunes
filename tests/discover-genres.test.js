const test = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const vm = require('node:vm');
const script = readFileSync(require.resolve('../wwwroot/js/discover-genres.js'), 'utf8');

// Advance the same clock for forward and interrupted animations without timers.
function fixture(count = 4, columns = 4) {
    const window = new EventTarget(), media = { matches: false };
    window.matchMedia = () => media;
    const frames = new Map();
    let now = 0, id = 0;
    const cards = Array.from({ length: count }, (_, i) => ({
        style: {}, offsetTop: 12 + Math.floor(i / columns) * 132, offsetHeight: 120
    }));
    const panel = { hidden: true, style: {}, isConnected: true, querySelectorAll: () => cards };
    const button = Object.assign(new EventTarget(), {
        dataset: {}, getAttribute: () => 'itMoreGenres',
        setAttribute(name, value) { this[name] = value; }
    });
    const document = {
        documentElement: { hasAttribute: name => name === 'data-it-rmot' && document.reduce },
        querySelector: () => button,
        getElementById: name => name === 'itMoreGenres' ? panel : null
    };
    vm.runInNewContext(script, {
        document, window, performance: { now: () => now },
        requestAnimationFrame(fn) { frames.set(++id, fn); return id; },
        cancelAnimationFrame(key) { frames.delete(key); }
    });
    return {
        window, document, media, panel, button, cards, frames,
        click() { button.dispatchEvent(new Event('click')); },
        advance(ms) {
            now += ms;
            const queued = [...frames.values()];
            frames.clear();
            queued.forEach(fn => fn(now));
        }
    };
}

test('extra genres drop in order and retract from the last card first', () => {
    const d = fixture();
    d.click();
    d.advance(130);
    const opacity = () => d.cards.map(card => Number(card.style.opacity));
    const [a, b, c, e] = opacity();
    assert.ok(a > b && b > 0 && !c && !e);
    assert.equal(d.panel.inert, true);
    d.advance(600);
    assert.equal(d.panel.inert, false);
    assert.equal(d.panel.hidden, false);
    assert.equal(d.button['aria-expanded'], 'true');
    d.click();
    d.advance(275);
    const values = opacity();
    assert.equal(values[0], 1);
    assert.ok(values[2] > values[3]);
    d.advance(300);
    assert.equal(d.button['aria-expanded'], 'false');
    assert.equal(d.panel.hidden, true);
    assert.equal(d.panel.style.height, '');
    assert.ok(d.cards.every(card => !card.style.transform && !card.style.opacity));
});

test('rapid reversals and repeated partial init events keep one animation', () => {
    const d = fixture();
    for (let i = 0; i < 3; i++) d.window.dispatchEvent(new Event('it:init-page'));
    d.click();
    d.advance(160);
    const height = parseFloat(d.panel.style.height);
    d.click();
    assert.equal(parseFloat(d.panel.style.height), height);
    d.advance(40);
    assert.ok(parseFloat(d.panel.style.height) < height);
    d.click();
    assert.equal(d.frames.size, 1);
    d.advance(680);
    assert.equal(d.panel.hidden, false);
    assert.equal(d.frames.size, 0);
    d.click();
    d.panel.isConnected = false;
    d.advance(10);
    assert.equal(d.frames.size, 0);
});

test('each extra row contributes its own height, including a partial mobile row', () => {
    for (const [count, columns, rows] of [[1, 4, 1], [4, 4, 1], [3, 2, 2], [4, 1, 4]]) {
        const d = fixture(count, columns);
        d.click();
        d.advance(300 + 80 * (count - 1));
        assert.equal(d.panel.style.height, 132 * rows + 'px');
        d.advance(200);
        assert.equal(d.panel.style.height, '');
    }
});

test('both reduced-motion settings apply instantly, including mid-animation', () => {
    const d = fixture();
    d.media.matches = true;
    d.click();
    assert.equal(d.panel.hidden, false);
    assert.equal(d.frames.size, 0);
    d.media.matches = false;
    d.click();
    d.advance(120);
    d.document.reduce = true;
    d.advance(16);
    assert.equal(d.panel.hidden, true);
    d.click();
    assert.equal(d.panel.hidden, false);
    assert.equal(d.frames.size, 0);
});
