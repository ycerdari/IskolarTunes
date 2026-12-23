const test = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const source = fs.readFileSync(require.resolve('../wwwroot/js/page-styles.js'), 'utf8');

function fixture(schedule = setTimeout) {
    const events = {};
    const links = [];
    const document = {
        baseURI: 'https://example.test/',
        head: { append(link) { link.remove(); links.push(link); link.parentNode = this; } },
        querySelector: () => null,
        querySelectorAll: () => links,
        addEventListener(type, handler) {
            assert.equal(events[type], undefined);
            events[type] = handler;
        },
        createElement() {
            return {
                dataset: {},
                before(link) {
                    link.remove();
                    links.splice(links.indexOf(this), 0, link);
                    link.parentNode = document.head;
                },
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
    document.head.append(previous);
    const window = {};
    const context = { document, window, location: new URL(document.baseURI), URL, DOMException, setTimeout: schedule, clearTimeout };
    vm.runInNewContext(source, context);
    vm.runInNewContext(source, context);
    const parsed = { querySelectorAll: () => ['new.css?v=3', 'new.css?v=3'].map(href =>
        ({ dataset: {}, getAttribute: () => href, remove() {} })) };
    return { links, previous, events, start: (signal, page = parsed) => window.itPageStyles(page, signal) };
}

test('new styles load around a reused sheet in cascade order without moving links on commit', async () => {
    const { links, previous, start } = fixture();
    previous.dataset.pageStyle = 'view';
    const page = { querySelectorAll: () => ['a.css', 'old.css', 'b.css', 'c.css'].map(href =>
        ({ dataset: {}, getAttribute: () => href, remove() {} })) };
    const pending = start(undefined, page);
    assert.deepEqual(links.map(link => new URL(link.href).pathname), ['/a.css', '/old.css', '/b.css', '/c.css']);
    assert.equal(links[1], previous);
    for (const link of links) {
        link.remove = () => assert.fail('moved a loaded sheet');
        if (link === previous) continue;
        link.sheet = { media: { mediaText: 'print' } };
        link.onload();
    }
    const apply = await pending;
    assert.equal(links[0].sheet.media.mediaText, 'print');
    apply(true);
    for (const link of links.filter(item => item !== previous)) {
        assert.equal(link.sheet.media.mediaText, 'all');
        assert.equal(link.dataset.staging, undefined);
    }
});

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
    const timers = [];
    const { events } = fixture((run, delay) => timers.push({ run, delay }));
    const link = { dataset: {}, matches: () => true, isConnected: true, sheet: {}, href: 'https://example.test/site.css?v=2' };
    events.error({ target: link });
    events.error({ target: link });
    assert.equal(timers.length, 1);
    const first = timers.shift();
    assert.ok(first.delay > 0);
    first.run();
    assert.equal(link.href, 'https://example.test/site.css?v=2&styleRetry=1');
    events.error({ target: link });
    const second = timers.shift();
    assert.ok(second.delay > first.delay);
    second.run();
    assert.equal(link.href, 'https://example.test/site.css?v=2&styleRetry=2');
    events.error({ target: link });
    assert.equal(timers.length, 0);
    link.href = 'https://fonts.googleapis.com/css2';
    events.error({ target: link });
    assert.equal(timers.length, 0);
    assert.equal(link.href, 'https://fonts.googleapis.com/css2');
    events.load({ target: link });
    assert.equal(link.media, 'all');
});

test('delayed recovery leaves discarded, replaced, loaded and staged links alone', () => {
    const timers = [];
    const { events } = fixture(run => timers.push(run));
    const href = 'https://example.test/site.css?v=2';
    for (const change of [{ isConnected: false }, { href: href + '3' }, { sheet: {} }]) {
        const link = { dataset: {}, matches: () => true, isConnected: true, href };
        events.error({ target: link });
        Object.assign(link, change);
        if (change.sheet) events.load({ target: link });
        timers.shift()();
        assert.equal(link.href, change.href || href);
    }
    events.error({ target: { dataset: { staging: 'true' }, matches: () => true, href } });
    assert.equal(timers.length, 0);
});
