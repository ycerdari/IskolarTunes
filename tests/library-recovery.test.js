const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const read = p => fs.readFileSync(path.join(__dirname, '..', p), 'utf8');

test('The persistent Library link stays text-only after likes and navigation', () => {
    const header = read('Views/Shared/Components/HeaderCounts/Default.cshtml');
    assert.match(header, /id="itLibraryLink"[^>]+>Library<\/a>/);
    assert.match(header, /it-notification-badge/);
    for (const file of ['site.js', 'likes.js']) {
        assert.doesNotMatch(read('wwwroot/js/' + file), /Library \(|favorite-count-url|refreshFavoriteCount/);
    }
});

test('Library and folder entries target authorized playlist details and use the intended row types', () => {
    for (const name of ['Index', 'Folder']) {
        const page = read('Views/Library/' + name + '.cshtml');
        assert.match(page, /Url.Action\("Details", "Playlists", new \{ id = (item.Id|playlistId) \}\)/);
    }
    assert.match(read('Views/Library/History.cshtml'), /Views\/Shared\/_TrackRow.cshtml/);
    assert.match(read('Views/Collections/_VaultCollection.cshtml'), /Views\/Collections\/_TrackRow.cshtml/);
    assert.match(read('Views/Playlists/Details.cshtml'), /data-save-order/);
});

test('Record size is reserved by the shell and the heart never replays the sleeve entrance', () => {
    const layout = read('Views/Shared/_Layout.cshtml');
    assert.match(layout.split('</head>')[0], /after-class-vault.css/);
    assert.match(read('Views/Shared/_VaultRecord.cshtml'), /<svg width="64" height="64"/);
    assert.match(read('wwwroot/css/after-class-vault.css'), /vault-sleeve:not\(\.vault-heart\)/);
});

test('Pins on this device accept both playlist URLs and disappear during a private session', () => {
    const listeners = {};
    const host = { children: [], replaceChildren() { this.children = []; }, append(child) { this.children.push(child); } };
    const section = { querySelector: () => host };
    let privacy = false;
    const store = ['/Playlists/Details/13','/collections/playlist/2','https://elsewhere.invalid/collections/playlist/3','/settings'];
    const document = {
        getElementById(id) { return id === 'itPins' ? section : id === 'itPersistentPlayer' ? { dataset: { listener: 'a' } } : null; },
        createElement() { return { setAttribute() {}, append(link) { this.link = link; } }; },
        querySelector() { return null; }, addEventListener() {}
    };
    const window = { itPlayer: { isPrivate: () => privacy }, addEventListener(k, fn) { listeners[k] = fn; } };
    vm.runInNewContext(read('wwwroot/js/listening.js'), {
        document, window, URL, location: { origin: 'https://app.invalid' },
        localStorage: { getItem: () => JSON.stringify(store.map(href => ({ title: 'Pin', href }))) }
    });
    listeners['it:init-page']();
    assert.deepEqual(host.children.map(c => c.link.href), store.slice(0,2));
    privacy = true;
    listeners['it-prefs']();
    assert.equal(section.hidden, true);
    assert.equal(host.children.length, 0);
});
