const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

test("a delayed follow response only updates the submitted artist's count", async () => {
    const count = { textContent: '0 followers' };
    const nextArtistCount = { textContent: '9 followers' };
    const button = { disabled: false, setAttribute() {} };
    const status = {};
    const form = {
        action: '/artists/follow',
        elements: { namedItem: () => ({ value: 'test' }) },
        closest: () => ({ querySelector: () => count }),
        querySelector: selector => selector.startsWith('button') ? button : status
    };
    let submit;
    let finishRequest;
    let visibleCount = count;
    const document = {
        addEventListener: (name, callback) => { if (name === 'submit') submit = callback; },
        querySelector: () => visibleCount
    };
    vm.runInNewContext(fs.readFileSync(path.join(__dirname, '../wwwroot/js/follows.js'), 'utf8'), {
        document, window: { itCheckSessionExpired: () => false }, FormData: class {},
        fetch: () => new Promise(resolve => { finishRequest = resolve; })
    });

    const pending = submit({ target: { closest: () => form }, preventDefault() {} });
    visibleCount = nextArtistCount;
    finishRequest({ ok: true, json: async () => ({ ok: true, data: { following: true, count: 1 } }) });
    await pending;
    assert.equal(count.textContent, '1 follower');
    assert.equal(nextArtistCount.textContent, '9 followers');
});
