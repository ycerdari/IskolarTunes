const test = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const source = fs.readFileSync(require.resolve('../wwwroot/js/after-class-vault.js'), 'utf8');

function vault() {
    const events = {};
    const on = (event, handler) => { events[event] = handler; };
    const state = { id: 7, source: 'October', playing: true, cover: true };
    const label = {
        dataset: {},
        replaceChildren() { this.image = null; },
        append(image) { this.image = image; }
    };
    const list = { dataset: { trackList: 'October' }, querySelector: () => null };
    const hero = {
        closest: () => list, querySelector: () => label,
        classList: { toggle(key, value) { state.spinning = value; } }
    };
    const document = {
        addEventListener: on, querySelectorAll: () => [], hidden: false,
        querySelector: key => key === '.vault-hero' ? hero : null,
        getElementById: () => ({ dataset: { coverUrl: '/media/' } })
    };
    const itPlayer = {
        getCurrentTrack: () => ({ id: state.id, hasCover: state.cover }),
        getPlaybackFlow: () => state.playing ? 'playing' : 'paused',
        source: () => state.source, sourcePlaylist: () => state.playlistId
    };
    vm.runInNewContext(source, { document, window: { itPlayer, addEventListener: on }, Image: class {} });
    return { state, events, label, document, list };
}

test('The sleeve stays put while the label changes only for the active list', () => {
    const { state, events, label } = vault();
    assert.equal(label.image.src, '/media/7');
    state.id = 8;
    events['player:changed']();
    assert.equal(label.image.src, '/media/8');
    state.cover = false;
    events['player:changed']();
    assert.equal(label.image, null);
    state.cover = true;
    state.source = 'November';
    events['player:changed']();
    assert.equal(label.image, null);
    assert.equal(state.spinning, false);
});

test('Pause and tab visibility stop rotation without reloading the label', () => {
    const { state, events, label, document } = vault();
    const original = label.image;
    assert.equal(state.spinning, true);
    state.playing = false;
    events['player:flow']();
    assert.equal(state.spinning, false);
    state.playing = true;
    document.hidden = true;
    events.visibilitychange();
    assert.equal(state.spinning, false);
    document.hidden = false;
    events.visibilitychange();
    assert.equal(state.spinning, true);
    assert.equal(label.image, original);
});

test('QA-V02 and QA-V03 playlists do not borrow artwork by title or shared song', () => {
    const { state, events, label, list } = vault();
    state.playlistId = '10';
    list.dataset.playlistId = '20';
    list.querySelector = selector => selector.startsWith('[data-play=') ? {} : null;
    for (const title of ['October', 'November']) {
        list.dataset.trackList = title;
        events['player:changed']();
        assert.equal(state.spinning, false);
        assert.equal(label.image, null);
    }
    list.dataset.playlistId = '10';
    events['player:changed']();
    assert.equal(label.image.src, '/media/7');
    assert.equal(state.spinning, true);
});
