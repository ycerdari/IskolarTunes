const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const root = path.resolve(__dirname, '..');
const read = relative => fs.readFileSync(path.join(root, relative), 'utf8');

test('scrapbook script remains valid JavaScript and exposes management actions', () => {
    const script = read('wwwroot/js/dedications.js');
    assert.doesNotThrow(() => new Function(script));
    assert.match(script, /data-ded-delete/);
    assert.match(script, /data-ded-archive/);
    assert.match(script, /data-ded-edit/);
    assert.match(script, /data-ded-duplicate/);
    assert.match(script, /RequestVerificationToken/);
    assert.match(script, /refreshPreview/);
});

test('dedication board has four distinct categories and owner-only menus', () => {
    const wall = read('Views/Dedications/_Wall.cshtml');
    for (const group of ['for-you', 'mine', 'public', 'archived'])
        assert.ok(wall.includes('data-ded-filter="' + group + '"'));
    assert.match(wall, /@if \(note\.IsMine\)/);
    assert.match(wall, /data-ded-delete/);
    assert.match(wall, /data-dedication-url/);
});

test('designer supports the paper, font, colors, recipient and privacy settings', () => {
    const composer = read('Views/Dedications/_Composer.cshtml');
    for (const input of ['paperTemplate', 'paperColor', 'handwriting', 'sticker', 'privacy', 'toName', 'message'])
        assert.ok(composer.includes('name="' + input + '"'), input);
    assert.match(composer, /_TrackPicker.*SongPicker\("dedication"/);
    const picker = read('Views/Shared/_TrackPicker.cshtml');
    assert.match(picker, /"Input.TrackId" : "trackId"/);
    assert.match(picker, /name="@field"/);
    for (const privacy of ['Public', 'Unlisted', 'Private'])
        assert.ok(composer.includes('value="' + privacy + '"'), privacy);
});

test('scrapbook has responsive chalkboard styling', () => {
    const css = read('wwwroot/css/dedications-scrapbook.css');
    assert.match(css, /\.it-ded-scrapbook/);
    assert.match(css, /\.ded-note-surface/);
    assert.match(css, /@media \(max-width:600px\)/);
    assert.match(css, /prefers-reduced-motion/);
});
