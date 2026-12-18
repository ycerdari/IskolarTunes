const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const source = fs.readFileSync(path.join(__dirname, '../wwwroot/js/after-class-artist.js'), 'utf8');

function mount(expandButton = null) {
    const events = {}, classes = new Set(), keys = {};
    const window = {
        itPlayer: { getCurrentTrack: () => ({ id: 12 }) },
        addEventListener(name, handler) { events[name] = handler; }
    };
    const row = {
        classList: { toggle(name, on) { row.selected = on; } },
        setAttribute(k, v) { this[k] = v; },
        removeAttribute(k) { delete this[k]; }
    };
    const play = { dataset: { play: '12' }, closest: () => row };
    const image = { complete: true, naturalWidth: 0, addEventListener() {} };
    const menu = {
        open: true, contains: target => target.inside,
        querySelector: () => ({ focus() { menu.focused = true; } }),
        addEventListener(name, handler) { keys[name] = handler; }
    };
    const page = {
        clientWidth: 348,
        classList: { toggle(name, on) { if (on) classes.add(name); else classes.delete(name); } },
        querySelector: selector => selector === '[data-expand-songs]' ? expandButton : menu,
        querySelectorAll: selector => selector === 'img' ? [image] : [play]
    };
    const document = { querySelector: () => page };
    vm.runInNewContext(source, { window, document });
    return { events, keys, window, document, page, row, classes, menu, image };
}

test('artist rows track the active song and detach after partial navigation', () => {
    const d = mount();
    assert.equal(d.row['aria-current'], 'true');
    d.window.itPlayer.getCurrentTrack = () => ({ id: 36 });
    d.events['player:changed']();
    assert.equal(d.row.selected, false);
    assert.equal(d.row['aria-current'], undefined);
    d.document.querySelector = () => null;
    d.events['it:init-page']();
    d.window.itPlayer.getCurrentTrack = () => ({ id: 12 });
    d.events['player:changed']();
    assert.equal(d.row.selected, false);
});

test('missing artwork exposes the fallback and small layouts respond to resizing', () => {
    const d = mount();
    assert.equal(d.image.hidden, true);
    assert.ok(d.classes.has('edition-small'));
    d.page.clientWidth = 200;
    d.events.resize();
    assert.ok(d.classes.has('edition-tiny'));
    d.page.clientWidth = 1180;
    d.events.resize();
    assert.equal(d.classes.size, 0);
});

test('release actions restore focus on Escape or a selection but leave outside clicks alone', () => {
    const d = mount();
    d.events.click({ target: { inside: false } });
    assert.equal(d.menu.open, false);
    assert.ok(!d.menu.focused);
    d.menu.open = true;
    d.keys.keydown({ key: 'Escape', preventDefault() {}, stopPropagation() {} });
    assert.ok(!d.menu.open && d.menu.focused);
    d.menu.open = true;
    d.menu.focused = false;
    d.events.click({ target: { inside: true, closest: selector => selector === 'button' } });
    assert.ok(!d.menu.open && d.menu.focused);
});

test('Popular shows five tracks to start and toggles the remaining songs', () => {
    const rows = Array.from({ length: 9 }, () => ({ hidden: false }));
    const expand = {
        previousElementSibling: { children: rows },
        setAttribute(key, value) { this[key] = value; },
        getAttribute(key) { return this[key]; },
        addEventListener(_, callback) { this.click = callback; }
    };
    mount(expand);
    assert.equal(rows.filter(row => !row.hidden).length, 5);
    assert.equal(expand['aria-expanded'], 'false');
    expand.click();
    assert.equal(expand['aria-expanded'], 'true');
    assert.ok(rows.every(row => !row.hidden));
    expand.click();
    assert.ok(rows.slice(5).every(row => row.hidden));
});
