const assert = require('node:assert/strict');
const test = require('node:test');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '..', 'wwwroot', 'js', 'song-story.js'), 'utf8');
function fixture() {
    const listeners = {};
    const status = { textContent: '' };
    const chapters = [0, 30, 75].map(start => ({
        dataset: { storyStart: String(start) }, attributes: {}, marker: { hidden: true },
        setAttribute(k, v) { this.attributes[k] = v; },
        removeAttribute(k) { delete this.attributes[k]; },
        querySelector() { return this.marker; }
    }));
    const page = { dataset: { storyTrack: '8' }, querySelectorAll() { return chapters; }, querySelector() { return status; } };
    let currentPage = page;
    let position = null;
    const window = {
        itPlayer: { getPlaybackPosition() { return position; } },
        addEventListener(name, callback) { listeners[name] = callback; }
    };
    vm.runInNewContext(source, { window, document: { querySelector() { return currentPage; } } });
    return {
        chapters, status, active: () => chapters.findIndex(c => c.attributes['aria-current'] === 'step'),
        progress(trackId, seconds) { position = { trackId, seconds }; listeners['player:progress']({ detail: position }); },
        refresh() { listeners['it:init-page'](); },
        leave() { currentPage = null; },
        enter() { currentPage = page; }
    };
}
test('song chapters follow the active track and seek position', () => {
    const f = fixture();
    assert.equal(f.active(), -1);
    f.progress(8, 0); assert.equal(f.active(), 0);
    f.progress(8, 30); assert.equal(f.active(), 1);
    f.progress(8, 95); assert.equal(f.active(), 2);
    f.progress(8, 15); assert.equal(f.active(), 0);
    assert.equal(f.chapters[0].marker.hidden, false);
    assert.equal(f.chapters[2].marker.hidden, true);
    assert.match(f.status.textContent, /0:15/);
    f.progress(7, 95); assert.equal(f.active(), -1);
    assert.match(f.status.textContent, /Play this song/);
});
test('story sync survives partial navigation and clears unrelated playback', () => {
    const f = fixture();
    f.leave(); f.progress(8, 75); f.enter(); f.refresh();
    assert.equal(f.active(), 2);
    f.progress(null, 90); assert.equal(f.active(), -1);
    f.progress(8, NaN); assert.equal(f.active(), -1);
});
