const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');

const script = fs.readFileSync('wwwroot/js/auth-slideshow.js', 'utf8');
function setup(photos, reduced = false) {
    const images = [], requests = [], timers = new Map();
    let now = 0;
    const layer = {
        dataset: { photos: JSON.stringify(photos) },
        get firstChild() { return images[0]; },
        get firstElementChild() { return images[0]; },
        get childElementCount() { return images.length; },
        append(img) { images.push(img); }
    };
    const button = Object.assign(new EventTarget(), {
        classList: { toggle() {} },
        setAttribute(name, value) { button[name] = value; }
    });
    const motion = Object.assign(new EventTarget(), { matches: reduced });
    const window = Object.assign(new EventTarget(), { matchMedia: () => motion });
    const document = Object.assign(new EventTarget(), {
        querySelector: selector => selector === '.ac-entry-photos' ? layer : button,
        documentElement: { hasAttribute: () => Boolean(document.reduced) }
    });
    class Image {
        dataset = {};
        set src(value) { this.url = value; requests.push(this); }
        removeAttribute(name) { if (name === 'src') this.url = null; }
        remove() { images.splice(images.indexOf(this), 1); }
    }
    function elapse(ms) {
        const end = now + ms;
        while (timers.size) {
            const [fn, at] = [...timers].sort((a, b) => a[1] - b[1])[0];
            if (at > end) break;
            now = at;
            timers.delete(fn);
            fn();
        }
        now = end;
    }
    function start() {
        vm.runInNewContext(script, {
            document, window, Image, performance: { now: () => now },
            setTimeout(fn, ms) { timers.set(fn, now + ms); return fn; },
            clearTimeout(fn) { timers.delete(fn); }
        });
    }
    start();
    return { requests, images, button, timers, elapse, motion, document, window, start };
}

test('one 15-second interval per photo, four fades, one preload and no duplicate starts', () => {
    const photos = Array.from({length: 20}, (_, i) => String(i));
    const { requests, images, elapse, start } = setup(photos);
    start();
    assert.equal(requests.length, 1);
    requests.shift().onload();
    for (let i = 1; i <= 21; i++) {
        const previous = images.at(-1);
        assert.equal(requests.length, 1);
        const image = requests.shift();
        assert.equal(image.url, photos[i % photos.length]);
        assert.equal(image.alt, '');
        image.onload();
        assert.equal(requests.length, 0);
        elapse(14_999);
        assert.equal(images.at(-1), previous);
        elapse(1);
        assert.deepEqual(images, [previous, image]);
        assert.equal(image.dataset.fade, ['cross', 'soft', 'warm', 'muted'][(i - 1) % 4]);
    }
});

test('a failed photo never replaces the last good cover or leaves a useless pause button', () => {
    const { requests, images, timers, button } = setup(['bad', 'a', 'broken']);
    requests.shift().onerror();
    requests.shift().onload();
    requests.shift().onerror();
    assert.equal(images[0].url, 'a');
    assert.equal(button.hidden, true);
    assert.equal(timers.size, 0);
    const allBad = setup(['bad']);
    allBad.requests.shift().onerror();
    assert.equal(allBad.images.length, 0);
    assert.equal(allBad.timers.size, 0);
});

test('pause, hidden tabs and unrelated preferences preserve the remaining visible time', () => {
    const { requests, images, timers, button, elapse, document, window } = setup(['a', 'b']);
    requests.shift().onload();
    elapse(5000);
    button.dispatchEvent(new Event('click'));
    requests.shift().onload();
    assert.equal(button['aria-label'], 'Play slideshow');
    assert.equal(timers.size, 0);
    elapse(20_000);
    button.dispatchEvent(new Event('click'));
    assert.equal(button['aria-label'], 'Pause slideshow');
    elapse(2000);
    window.dispatchEvent(new Event('it-prefs'));
    document.hidden = true;
    document.dispatchEvent(new Event('visibilitychange'));
    elapse(60_000);
    assert.equal(timers.size, 0);
    document.hidden = false;
    document.dispatchEvent(new Event('visibilitychange'));
    elapse(7999);
    assert.equal(images.length, 1);
    elapse(1);
    assert.equal(images.at(-1).url, 'b');
    assert.equal(requests[0].url, 'a');
});

test('a stalled preload is skipped and a late replacement never flashes a blank frame', () => {
    const { requests, images, elapse } = setup(['a', 'stalled', 'slow']);
    requests.shift().onload();
    const stale = requests.shift();
    const lateCallback = stale.onload;
    elapse(15_000);
    assert.equal(stale.url, null);
    lateCallback();
    assert.equal(images.length, 1);
    assert.equal(requests[0].url, 'slow');
    requests.shift().onload();
    assert.deepEqual(images.map(i => i.url), ['a', 'slow']);
    requests.shift().onload();
    elapse(15_000);
    assert.equal(images.at(-1).url, 'a');
});

test('decoding must complete before display and a rejected decode skips to the next photo', async () => {
    const { requests, images } = setup(['bad', 'b', 'c']);
    const bad = requests.shift();
    bad.decode = () => Promise.reject(new Error('corrupt image'));
    bad.onload();
    await Promise.resolve();
    assert.equal(images.length, 0);
    const good = requests.shift();
    good.decode = () => Promise.resolve();
    good.onload();
    assert.equal(images.length, 0);
    await Promise.resolve();
    assert.equal(images[0].url, 'b');
});

test('system and account reduced motion each keep one still image', () => {
    const { motion, requests, timers, button, document, window } = setup(['a', 'b'], true);
    requests.shift().onload();
    assert.equal(button.hidden, true);
    assert.equal(timers.size, 0);
    motion.matches = false;
    motion.dispatchEvent(new Event('change'));
    requests.shift().onload();
    assert.equal(button.hidden, false);
    assert.equal(timers.size, 1);
    document.reduced = true;
    window.dispatchEvent(new Event('it-prefs'));
    assert.equal(button.hidden, true);
    assert.equal(timers.size, 0);
});
