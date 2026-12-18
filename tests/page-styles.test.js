const test = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const source = fs.readFileSync(require.resolve('../wwwroot/js/page-styles.js'), 'utf8');

function fixture() {
    const events = {};
    const links = [];
    const document = {
        baseURI: 'https://example.test/',
        head: { append(link) { link.remove(); links.push(link); } },
        querySelector: () => null,
        querySelectorAll: () => links,
        addEventListener(type, handler) {
            assert.equal(events[type], undefined);
            events[type] = handler;
        },
        createElement() {
            return {
                dataset: {},
                remove() {
                    const i = links.indexOf(this);
                    if (i >= 0) links.splice(i, 1);
                }
            };
        }
    };
    const previous = document.createElement();
    previous.href = document.baseURI + 'old.css';
    previous.sheet = {};
    links.push(previous);
    const window = {};
    const context = { document, window, location: new URL(document.baseURI), URL, DOMException, setTimeout, clearTimeout };
    vm.runInNewContext(source, context);
    vm.runInNewContext(source, context);
    const parsed = { querySelectorAll: () => ['new.css?v=3', 'new.css?v=3'].map(href =>
        ({ dataset: {}, getAttribute: () => href, remove() {} })) };
    return { links, previous, events, start: signal => window.itPageStyles(parsed, signal) };
}

test('partial styles activate once, only after a committed navigation', async () => {
    const { links, previous, start } = fixture();
    const pending = start();
    assert.equal(links.length, 2);
    const next = links[1];
    assert.equal(next.media, 'print');
    next.onload();
    const apply = await pending;
    assert.equal(links[0], previous);
    apply(true);
    assert.deepEqual(links, [next]);
    assert.equal(next.media, 'all');
});

test('style failure retries once with the asset version and preserves the old view', async () => {
    const { links, previous, start } = fixture();
    const pending = start();
    links[1].onerror();
    assert.match(links[1].href, /new.css\?v=3&styleRetry=1$/);
    links[1].onerror();
    await assert.rejects(pending, /unavailable/);
    assert.deepEqual(links, [previous]);
});

test('superseded stylesheet loads are discarded before and after load', async () => {
    const { links, previous, start } = fixture();
    const cancel = new AbortController();
    const request = start(cancel.signal);
    cancel.abort();
    await assert.rejects(request, { name: 'AbortError' });
    assert.deepEqual(links, [previous]);
    const pending = start();
    links[1].onload();
    (await pending)(false);
    assert.deepEqual(links, [previous]);
});

test('initial local CSS has bounded recovery and optional fonts cannot enter it', () => {
    const { events } = fixture();
    const link = { dataset: {}, matches: () => true, href: 'https://example.test/site.css?v=2' };
    events.error({ target: link });
    assert.equal(link.href, 'https://example.test/site.css?v=2&styleRetry=1');
    events.error({ target: link });
    assert.equal(link.href, 'https://example.test/site.css?v=2&styleRetry=1');
    link.href = 'https://fonts.googleapis.com/css2';
    events.error({ target: link });
    assert.equal(link.href, 'https://fonts.googleapis.com/css2');
    events.load({ target: link });
    assert.equal(link.media, 'all');
});
