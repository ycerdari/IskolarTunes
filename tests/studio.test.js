const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');

function studio() {
    function element() {
        return {
            events: {}, dataset: {}, children: [],
            addEventListener(name, callback) { this.events[name] = callback; },
            append(...children) { this.children = children; },
            setAttribute(key, value) { this[key] = value; },
            getAttribute(key) { return this[key]; },
            removeAttribute(key) { delete this[key]; },
            after(player) { player.owner = this; },
            remove() { this.owner = null; },
            focus() { this.focused = true; }
        };
    }
    const buttons = ['first', 'second'].map(name => ({
        ...element(), hidden: true, dataset: { previewUrl: '/media/' + name },
        'aria-label': 'Preview ' + name, parentElement: { querySelector() { return {}; } }
    }));
    const players = [];
    const audio = { ...element(), pause() { this.paused = true; }, load() {},
        play() { this.paused = false; return Promise.resolve(); } };
    const window = element();
    const document = { ...element(), createElement: element, getElementById() { return null; },
        querySelectorAll(selector) { return selector === '[data-preview-url]' ? buttons : []; } };
    vm.runInNewContext(fs.readFileSync(require.resolve('../wwwroot/js/studio.js'), 'utf8'), {
        document, window, Audio: function () { players.push(audio); return audio; }
    });
    return { buttons, players, audio, window };
}

test('Studio moves the same audio controls between rows and releases media on pagehide', () => {
    const { buttons: [first, second], audio, players, window } = studio();
    assert.equal(audio.src, undefined);
    first.events.click();
    assert.equal(audio.src, '/media/first');
    second.events.click();
    assert.equal(players.length, 1);
    assert.equal(audio.src, '/media/second');
    assert.equal(audio['aria-label'], 'Preview second');
    assert.equal(first.hidden, false);
    assert.equal(second.hidden, true);
    window.events.pagehide();
    assert.equal(second.hidden, false);
    assert.equal(audio.paused, true);
    assert.equal(audio.src, undefined);
});

test('Both studio catalogs use one preview partial with a native link fallback', () => {
    const read = name => fs.readFileSync(require.resolve('../Views/Studio/' + name + '.cshtml'), 'utf8');
    for (const name of ['Tracks', 'Preview']) {
        assert.match(read(name), /<partial name="_StudioPreview"/);
        assert.doesNotMatch(read(name), /<audio/);
    }
    assert.match(read('_StudioPreview'), /data-preview-fallback/);
});
