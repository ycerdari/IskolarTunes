const { test } = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const script = fs.readFileSync(require.resolve('../wwwroot/js/upload-form.js'), 'utf8');

// Minimal controls let the real form script run without a DOM package or network.
function control(value = '') {
    const events = {};
    return {
        value, dataset: {}, textContent: '', parentElement: {}, files: [],
        addEventListener(type, fn) { events[type] = fn; },
        fire(type, event = {}) { events[type](event); },
        setCustomValidity(message) { this.error = message; },
        setAttribute(key, val) { this[key] = val; },
        getAttribute(key) { return this[key]; },
        removeAttribute(key) { delete this[key]; },
        pause() {}, load() {}, focus() {}
    };
}

function editor(savedCover = '/saved-cover', transport = {}) {
    const names = [
        'track-title', 'release-title', 'release-type', 'existing-release', 'use-existing-release',
        'upload-submit', 'upload-progress', 'stop-upload', 'upload-message', 'meter', 'visibility-hint', 'release-summary', 'proof-title',
        'audio-file', 'audio-meta', 'audio-preview', 'clear-audio',
        'cover-file', 'cover-info', 'cover-proof', 'cover-label', 'clear-cover',
        'genre-count', 'genre-limit', 'find-genre', 'genre-results', 'custom-genre'
    ];
    const fields = Object.fromEntries(names.map(key => [key, control()]));
    const existing = fields['existing-release'];
    const option = (value, name, type) => ({ value, textContent: name, dataset: { releaseType: type, releaseTitle: name } });
    existing.options = [option('', 'Choose an existing release'), option('1', 'Quiet Current', 'Single')];
    Object.defineProperty(existing, 'selectedOptions', { get: () => existing.options.filter(o => o.value === existing.value) });
    fields['release-type'].value = 'Single';
    fields['cover-proof'].src = savedCover;
    fields['cover-file'].accept = '.jpg,.jpeg,.png,.webp';
    fields['audio-file'].accept = '.mp3,.m4a';
    fields['audio-file'].dataset.maxBytes = '1024';
    fields['cover-file'].dataset.maxBytes = '500';
    const visibility = ['Public', 'Unlisted', 'Draft'].map(control);
    visibility[2].checked = true;
    const genres = ['Synth', 'Rock', 'Jazz', 'Indie', 'Ambient', 'Others'].map(value => {
        const choice = control(value);
        choice.dataset.otherGenre = String(value === 'Others');
        const chip = { textContent: value };
        choice.closest = () => chip;
        return choice;
    });
    const form = control();
    form.classList = { toggle(key, value) { form[key] = value; } };
    form.querySelectorAll = key => key === 'audio' ? [fields['audio-preview']]
        : key === '[data-genre-choice]' ? genres : visibility;
    form.querySelector = key => key === 'progress' ? fields.meter : fields[key.slice(6, -1)];
    const window = Object.assign(control(), transport);
    window.setTimeout = () => {};
    const probes = [], revoked = [];
    class Image { constructor() { probes.push(this); } }
    vm.runInNewContext(script, {
        document: { querySelector: () => form, addEventListener() {} }, window, Image, ...transport,
        URL: { createObjectURL: file => 'blob:' + file.name, revokeObjectURL: url => revoked.push(url) }
    });
    function choose(field, name, size = 12) {
        fields[field].files = name ? [{ name, size }] : [];
        fields[field].fire('change');
    }
    return { fields, existing, genres, visibility, window, probes, revoked, choose, form };
}

test('Switching releases preserves a typed name and never submits placeholder text', () => {
    const { fields, existing } = editor();
    const name = fields['release-title'];
    const use = fields['use-existing-release'];
    name.value = 'Blue Hour';
    use.checked = true;
    use.fire('change');
    assert.equal(name.value, '');
    assert.equal(existing.required, true);
    existing.value = '1';
    existing.fire('change');
    assert.equal(name.value, 'Quiet Current');
    fields['release-type'].value = 'Album';
    fields['release-type'].fire('change');
    assert.equal(existing.value, '');
    assert.equal(name.value, '');
    use.checked = false;
    use.fire('change');
    assert.equal(name.value, 'Blue Hour');
    assert.equal(name.readOnly, false);
    assert.equal(existing.disabled, true);
});

test('Cover selection ignores stale decodes, restores the saved cover and releases blob URLs', () => {
    const { fields, probes, revoked, choose } = editor();
    choose('cover-file', 'one.jpg');
    choose('cover-file', 'two.webp');
    probes[1].onload();
    probes[0].onload();
    assert.equal(fields['cover-proof'].src, 'blob:two.webp');
    assert.equal(fields['cover-label'].src, 'blob:two.webp');
    choose('cover-file', null);
    assert.equal(fields['cover-proof'].src, '/saved-cover');
    assert.deepEqual(revoked, ['blob:one.jpg', 'blob:two.webp']);
    choose('cover-file', 'large.png', 501);
    assert.match(fields['cover-file'].error, /size limit/);
    assert.equal(probes.length, 2);
    choose('cover-file', 'broken.jpeg');
    probes[2].onerror();
    assert.equal(fields['cover-proof'].src, '/saved-cover');
    assert.equal(revoked[2], 'blob:broken.jpeg');
});

test('Audio feedback respects server limits, protects edited titles and clears old previews', () => {
    const { fields, revoked, choose, window } = editor();
    choose('audio-file', 'large.mp3', 1025);
    assert.match(fields['audio-file'].error, /size limit/);
    choose('audio-file', 'demo.txt');
    assert.match(fields['audio-file'].error, /formats/);
    choose('audio-file', 'Morning Signal.MP3');
    assert.equal(fields['proof-title'].textContent, 'Morning Signal');
    assert.equal(fields['audio-file'].error, '');
    fields['track-title'].value = 'My song';
    fields['track-title'].fire('input');
    choose('audio-file', 'other.m4a');
    assert.equal(fields['proof-title'].textContent, 'My song');
    window.fire('pagehide', { persisted: true });
    assert.deepEqual(revoked, ['blob:Morning Signal.MP3']);
    window.fire('pagehide', { persisted: false });
    assert.deepEqual(revoked, ['blob:Morning Signal.MP3', 'blob:other.m4a']);
});

test('Genre search keeps selections available and enforces the five-genre limit', () => {
    const { fields, genres } = editor();
    for (const genre of genres) {
        genre.checked = true;
        genre.fire('change');
    }
    assert.equal(genres[5].checked, false);
    assert.equal(fields['genre-count'].textContent, '5');
    fields['find-genre'].value = 'zzz';
    fields['find-genre'].fire('input');
    assert.equal(genres[0].closest().hidden, false);
    assert.equal(genres[5].closest().hidden, true);
    assert.match(fields['genre-results'].textContent, /No matches/);
});

test('Draft, unlisted and public actions are distinct and a restored page can submit again', () => {
    const { fields, visibility, form, window } = editor();
    const action = fields['upload-submit'];
    assert.equal(action.textContent, 'Save draft');
    visibility[2].checked = false;
    visibility[1].checked = true;
    visibility[1].fire('change');
    assert.equal(action.textContent, 'Save as unlisted');
    visibility[1].checked = false;
    visibility[0].checked = true;
    visibility[0].fire('change');
    assert.equal(action.textContent, 'Publish track');
    form.fire('submit');
    assert.equal(action.disabled, true);
    let prevented = false;
    form.fire('submit', { preventDefault() { prevented = true; } });
    assert.equal(prevented, true);
    window.fire('pageshow', { persisted: true });
    assert.equal(action.disabled, false);
    assert.equal(fields['upload-progress'].hidden, true);
});

test('Proof record turns only while audio is playing and ready', () => {
    const { fields, form } = editor();
    const audio = fields['audio-preview'];
    audio.readyState = 4;
    audio.paused = false;
    form.fire('playing');
    assert.equal(form.previewing, true);
    audio.readyState = 1;
    form.fire('waiting');
    assert.equal(form.previewing, false);
    audio.readyState = 4;
    audio.paused = true;
    form.fire('pause');
    assert.equal(form.previewing, false);
});

test('Selecting an album previews its jacket until a new cover is chosen, and clearing restores it', () => {
    const { fields, existing, choose, probes } = editor(null);
    existing.options[1].dataset.releaseCover = '/media/cover/7';
    fields['use-existing-release'].checked = true;
    fields['use-existing-release'].fire('change');
    existing.value = '1';
    existing.fire('change');
    assert.equal(fields['cover-proof'].src, '/media/cover/7');
    choose('cover-file', 'new.jpg');
    probes[0].onload();
    assert.equal(fields['cover-label'].src, 'blob:new.jpg');
    choose('cover-file', null);
    assert.equal(fields['cover-label'].src, '/media/cover/7');
    fields['use-existing-release'].checked = false;
    fields['use-existing-release'].fire('change');
    assert.equal(fields['cover-proof'].hidden, true);
});

test('upload progress, duplicate guard, stop, retry and validation use the same form', () => {
    const requests = [];
    class XMLHttpRequest {
        upload = {};
        open(method) { assert.equal(method, 'POST'); }
        setRequestHeader(name, value) { assert.deepEqual([name, value], ['X-Studio-Upload', '1']); }
        send(data) { assert.equal(data.form, form); requests.push(this); }
        abort() { this.onabort(); }
    }
    class FormData { constructor(form) { this.form = form; } }
    const { form, fields } = editor(null, { XMLHttpRequest, FormData });
    const submit = () => form.fire('submit', { preventDefault() {} });
    submit();
    submit();
    assert.equal(requests.length, 1);
    requests[0].upload.onprogress({ lengthComputable: true, loaded: 3, total: 4 });
    assert.equal(fields.meter.value, 75);
    fields['stop-upload'].fire('click');
    assert.equal(fields['upload-submit'].disabled, false);
    submit();
    requests[1].upload.onload();
    assert.equal(fields['stop-upload'].hidden, true);
    Object.assign(requests[1], { status: 422, response: { errors: ['Select a genre.'] } }).onload();
    assert.equal(fields['upload-message'].textContent, 'Select a genre.');
    assert.equal(fields['upload-submit'].disabled, false);
    submit();
    requests[2].onerror();
    assert.match(fields['upload-message'].textContent, /Check My tracks/);
});

test('QA-P05 and QA-P06 only an automatic track title follows file changes', () => {
    const { fields, choose } = editor();
    const title = fields['track-title'];
    choose('audio-file', 'First.mp3');
    assert.equal(title.value, 'First');
    fields['audio-file'].files = [];
    fields['clear-audio'].fire('click');
    assert.equal(title.value, '');
    choose('audio-file', 'Second.mp3');
    assert.equal(title.value, 'Second');
    choose('audio-file', 'Third.mp3');
    assert.equal(title.value, 'Third');
    title.value = 'Artist choice';
    title.fire('input');
    choose('audio-file', 'Fourth.mp3');
    assert.equal(title.value, 'Artist choice');
    assert.equal(fields['proof-title'].textContent, 'Artist choice');
    fields['audio-preview'].duration = 238.2;
    fields['audio-preview'].onloadedmetadata();
    assert.match(fields['audio-meta'].textContent, /3:59$/);
});
