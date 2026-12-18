const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const script = fs.readFileSync(path.join(__dirname, '../wwwroot/js/after-class-spotlight.js'), 'utf8');
const song = id => ({ id, title: 'Song ' + id, artist: 'Artist ' + id, duration: 87, hasCover: true });

function discover() {
    const window = new EventTarget(), document = new EventTarget(), media = new EventTarget();
    const animations = [], style = new Map(), classes = new Set(), nodes = new Map();
    function element(dataset = {}) {
        return {
            dataset, isConnected: true,
            querySelector(selector) {
                if (!nodes.has(selector)) nodes.set(selector, element());
                return nodes.get(selector);
            },
            setAttribute(k, v) { this[k] = v; },
            removeAttribute(k) { delete this[k]; },
            animate() {
                const animation = { cancel() { this.cancelled = true; } };
                animations.push(animation);
                return animation;
            },
            classList: { toggle(k, on) { if (on) classes.add(k); else classes.delete(k); } }
        };
    }
    const home = element(), node = key => home.querySelector(key);
    const tile = element({ play: '1' });
    home.querySelectorAll = selector => ({
        '#itInitialQueue li': [element({ id: '1', artistId: 'initial' })],
        '.it-shelf [data-play]': [tile],
        '.it-shelf .it-art img': []
    })[selector];
    node('[data-spot-details]').dataset.spotDetails = '/Tracks/Details';
    node('[data-spot-label]').textContent = 'Latest release';
    node('[data-play]').dataset.play = '1';
    node('[data-artist-base]').dataset.artistBase = '/artists/__artist__';
    node('.ac-pressing').style = {
        setProperty: (k, v) => style.set(k, v), removeProperty: k => style.delete(k)
    };
    class Image extends EventTarget {
        getAttribute(k) { return this[k]; }
        remove() { this.parentNode.image = null; this.parentNode = null; }
        finish(ok) {
            this.complete = true;
            this.naturalWidth = ok ? 512 : 0;
            this.dispatchEvent(new Event(ok ? 'load' : 'error'));
        }
    }
    const jacket = node('.ac-jacket');
    jacket.querySelector = () => jacket.image;
    jacket.appendChild = image => { jacket.image = image; image.parentNode = jacket; };
    const original = new Image();
    original.src = '/cover/1';
    original.finish(true);
    jacket.appendChild(original);

    let current = null, playing = false, mounted = true;
    document.documentElement = { hasAttribute: () => !!document.reduced };
    document.baseURI = 'https://example.test/';
    document.getElementById = () => element({ coverUrl: '/cover/' });
    document.querySelector = () => mounted ? home : null;
    window.matchMedia = () => media;
    window.itPlayer = {
        getCurrentTrack: () => current, isPlaying: () => playing, trackFromElement: song
    };
    const fire = name => window.dispatchEvent(new Event(name));
    vm.runInNewContext(script, { window, document, Image, URL });
    return {
        node, style, classes, document, media, original, jacket, animations, fire,
        play(track, active = true) { current = track; playing = active; fire('player:changed'); },
        mount(value) { mounted = value; fire('it:init-page'); }
    };
}

test('Discover reuses the initial cover and pauses without replacing the record', () => {
    const d = discover();
    assert.equal(d.jacket.image, d.original);
    assert.match(d.style.get('--ac-label-art'), /cover\/1"/);
    assert.equal(new URL(d.node('[data-artist-base]').href).pathname, '/artists/initial');
    d.play(song(1));
    assert.ok(d.classes.has('ac-playing'));
    assert.equal(d.node('[data-cut-action]').textContent, 'Pause');
    d.play(song(1), false);
    assert.equal(d.node('[data-spot-action]').textContent, 'Play now');
    assert.equal(d.classes.has('ac-playing'), false);
    assert.equal(d.animations.length, 0);
});

test('Discover changes the play target, artist, sleeve and disc together on skips', () => {
    const d = discover();
    d.play(song(2));
    const slow = d.jacket.image;
    assert.equal(d.node('[data-artist-base]').href, undefined);
    assert.equal(d.style.has('--ac-label-art'), false);
    d.play({ ...song(3), artistId: 'a & b', title: '<Live>' });
    const img = d.jacket.image;
    assert.equal(img.src, '/cover/3');
    img.finish(true);
    slow.finish(true);
    assert.match(d.style.get('--ac-label-art'), /cover\/3"/);
    assert.equal(d.node('#heroTitle').textContent, '<Live>');
    assert.equal(d.node('[data-play]').dataset.play, '3');
    assert.equal(d.node('.it-song-more')['aria-label'], 'Options for <Live>');
    assert.equal(d.node('[data-spot-time]').textContent, '1:27');
    assert.equal(new URL(d.node('[data-artist-base]').href).pathname, '/artists/a%20%26%20b');
    d.play({ ...song(3), duration: 99 });
    assert.equal(d.jacket.image, img);
    assert.equal(d.animations.length, 4);
});

test('Broken and missing covers fall back to the same sleeve with distinct stable disc tints', () => {
    const d = discover();
    d.play(song(6));
    const hue = d.style.get('--ac-hue');
    d.jacket.image.finish(false);
    assert.equal(d.jacket.image, null);
    assert.equal(d.style.has('--ac-label-art'), false);
    d.play({ ...song(11), hasCover: false });
    assert.equal(d.jacket.image, null);
    assert.equal(d.node('.ac-pressing').dataset.sleeve, '1');
    assert.notEqual(d.style.get('--ac-hue'), hue);
    d.play(song(6));
    assert.equal(d.style.get('--ac-hue'), hue);
});

test('Discover cancels motion on preference changes and skips hidden or reduced-motion reveals', () => {
    const d = discover();
    d.play(song(2));
    d.document.reduced = true;
    d.fire('it-prefs');
    assert.ok(d.animations.every(a => a.cancelled));
    d.play(song(3));
    d.document.reduced = false;
    d.media.matches = true;
    d.play(song(4));
    d.media.matches = false;
    d.document.hidden = true;
    d.document.dispatchEvent(new Event('visibilitychange'));
    d.play(song(5));
    assert.equal(d.classes.has('ac-in-view'), false);
    assert.equal(d.animations.length, 2);
    assert.equal(d.jacket.image.src, '/cover/5');
});

test('Partial navigation detaches Discover and remounts it on the active song only once', () => {
    const d = discover();
    d.mount(false);
    d.play(song(2));
    assert.equal(d.jacket.image, d.original);
    d.mount(true);
    d.mount(true);
    assert.equal(d.jacket.image.src, '/cover/2');
    d.play(song(3));
    assert.equal(d.animations.length, 2);
});

test('the spotlight follows playback and restores the release label when paused on the original song', () => {
    const d = discover();
    const label = d.node('[data-spot-label]');
    assert.equal(label.textContent, 'Latest release');
    d.play(song(2));
    assert.equal(label.textContent, 'Now playing');
    assert.equal(new URL(d.node('[data-spot-details]').href).searchParams.get('id'), '2');
    d.play(song(2), false);
    assert.equal(label.textContent, 'In your queue');
    d.play(song(1), false);
    assert.equal(label.textContent, 'Latest release');
});
