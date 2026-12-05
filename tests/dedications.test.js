const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

test('dedication wall cards use each note’s routed URL and open the reader', async () => {
    const root = path.join(__dirname, '..');
    const wall = fs.readFileSync(path.join(root, 'Views', 'Dedications', '_Wall.cshtml'), 'utf8');
    assert.match(wall, /data-dedication-url="@Url.Action\("Details", "Dedications", new \{ id = note.Id \}\)"/);

    const events = {};
    const host = {};
    const reader = { showModal() { this.open = true; } };
    const document = {
        readyState: 'loading',
        addEventListener(event, handler) { events[event] = handler; },
        getElementById(id) { return { dedicationDialogs: host, dedicationReader: reader }[id]; }
    };
    const calls = [];
    const sandbox = {
        window: { addEventListener() {}, itCheckSessionExpired: () => false },
        document,
        fetch: async (url, options) => {
            calls.push({ url, options });
            return { ok: true, text: async () => '<dialog id="dedicationReader"></dialog>' };
        },
        Element: class {}
    };
    vm.runInNewContext(fs.readFileSync(path.join(root, 'wwwroot', 'js', 'dedications.js'), 'utf8'), sandbox);
    const button = new sandbox.Element();
    const routedUrl = '/campus/dedications/details/42';
    button.closest = selector => selector === '[data-dedication-url]' ? button : null;
    button.getAttribute = name => name === 'data-dedication-url' ? routedUrl : null;
    events.click({ target: button });
    await new Promise(resolve => setImmediate(resolve));

    assert.equal(calls.length, 1);
    assert.equal(calls[0].url, routedUrl);
    assert.equal(calls[0].options.redirect, 'manual');
    assert.equal(reader.open, true);
});
