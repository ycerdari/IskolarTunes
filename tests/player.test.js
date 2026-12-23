const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

const likesSource = fs.readFileSync(path.join(__dirname, '..', 'wwwroot', 'js', 'likes.js'), 'utf8');
const playerSource = fs.readFileSync(path.join(__dirname, '..', 'wwwroot', 'js', 'player.js'), 'utf8');

class FakeClassList {
    constructor() { this.values = new Set(); }
    add(value) { this.values.add(value); }
    remove(value) { this.values.delete(value); }
    toggle(value, force) {
        const shouldAdd = force === undefined ? !this.values.has(value) : force;
        if (shouldAdd) this.values.add(value); else this.values.delete(value);
        return shouldAdd;
    }
}

class FakeElement {
    constructor(attributes = {}) {
        this.attributes = { ...attributes };
        this.dataset = {};
        this.children = [];
        this.listeners = {};
        this.classList = new FakeClassList();
        this.style = { setProperty() { } };
        this.value = '';
        this.disabled = false;
        this._textContent = '';
    }
    get textContent() { return this._textContent; }
    set textContent(value) { this._textContent = String(value); this.children = []; }
    getAttribute(name) { return Object.hasOwn(this.attributes, name) ? this.attributes[name] : null; }
    setAttribute(name, value) { this.attributes[name] = String(value); }
    removeAttribute(name) { delete this.attributes[name]; }
    appendChild(child) { this.children.push(child); return child; }
    addEventListener(name, callback) { (this.listeners[name] ||= []).push(callback); }
    dispatch(name, event = {}) { (this.listeners[name] || []).forEach(callback => callback.call(this, event)); }
    querySelector(selector) {
        const match = /^\[data-queue-track="(\d+)"\]$/.exec(selector);
        if (!match) return null;
        for (const child of this.children) {
            if (child.getAttribute('data-queue-track') === match[1]) return child;
            const found = child.querySelector(selector);
            if (found) return found;
        }
        return null;
    }
    querySelectorAll() { return []; }
    closest() { return null; }
    contains(target) { return this === target || this.children.some(child => child.contains(target)); }
    focus() { this.ownerDocument.activeElement = this; }
}

class FakeAudio extends FakeElement {
    constructor() {
        super();
        this.src = '';
        this.currentTime = 0;
        this.duration = 180;
        this.volume = 1;
        this.paused = true;
        this.playCalls = 0;
    }
    getAttribute(name) { return name === 'src' ? (this.src || null) : super.getAttribute(name); }
    removeAttribute(name) { if (name === 'src') this.src = ''; else super.removeAttribute(name); }
    play() { this.playCalls++; this.paused = false; this.dispatch('play'); return Promise.resolve(); }
    pause() { this.paused = true; this.dispatch('pause'); }
    load() { }
}

function createPlayer({ queue = [], pageTracks = [], prefs = {}, saved = null } = {}) {
    const storage = new Map();
    if (saved) storage.set('it-player', JSON.stringify(saved));
    const localStorage = {
        getItem(key) { return storage.has(key) ? storage.get(key) : null; },
        setItem(key, value) { storage.set(key, String(value)); }
    };
    const audio = new FakeAudio();
    const root = new FakeElement({
        'data-audio-url': '/media/audio/',
        'data-cover-url': '/media/cover/',
        'data-play-url': '/tracks/recordplay',
        'data-like-url': '/tracks/togglelike'
    });
    const home = new FakeElement({ 'data-start': String(queue[0]?.id || '') });
    const initialQueue = queue.map(track => new FakeElement({
        'data-id': String(track.id),
        'data-title': track.title || '',
        'data-artist': track.artist || '',
        'data-genre': track.genre || '',
        'data-college': track.college || '',
        'data-duration': String(track.duration || 0),
        'data-has-cover': String(track.hasCover === true),
        'data-liked': track.liked ? '1' : '0',
        'data-likes': String(track.likes || 0)
    }));
    const pagePlayElements = pageTracks.map(track => new FakeElement({
        'data-play': String(track.id),
        'data-title': track.title || '',
        'data-artist': track.artist || '',
        'data-genre': track.genre || '',
        'data-college': track.college || '',
        'data-duration': String(track.duration || 0),
        'data-has-cover': String(track.hasCover === true)
    }));
    const ids = new Map([
        ['itPersistentPlayer', root], ['audio', audio], ['itPlayer', home],
        ['itLoop', new FakeElement()], ['itSleep', new FakeElement()], ['itSpeed', new FakeElement()],
        ['itSeek', new FakeElement()], ['itTime', new FakeElement()], ['itDur', new FakeElement()],
        ['itTicker', new FakeElement()], ['itTickerSub', new FakeElement()],
        ['itJourneyHeart', new FakeElement({ 'data-action': 'like' })], ['itVolume', new FakeElement()], ['itRepeat', new FakeElement({ 'data-action': 'repeat' })],
        ['itQueue', new FakeElement()], ['itStops', new FakeElement()], ['itNowPlaying', new FakeElement()]
    ]);
    const panel = new FakeElement();
    panel.inert = true;
    ids.set('itPlayerPanel', panel);
    const tabs = ['now', 'queue'].map(name => {
        const title = name === 'now' ? 'Now' : 'Queue';
        const tab = new FakeElement({ 'role': 'tab', 'data-panel-tab': name });
        tab.closest = selector => selector === '[role="tab"]' ? tab : null;
        const body = new FakeElement();
        body.id = 'itPanel' + title;
        panel.appendChild(tab);
        panel.appendChild(body);
        body.appendChild(ids.get(name === 'now' ? 'itNowPlaying' : 'itQueue'));
        ids.set('itTab' + title, tab);
        ids.set(body.id, body);
        return tab;
    });
    const queueOpener = new FakeElement({ 'data-action': 'show-panel', 'data-panel-tab': 'queue' });
    queueOpener.closest = selector => selector === '[data-action]' ? queueOpener : null;
    ids.set('queueOpener', queueOpener);
    const documentListeners = {};
    const windowListeners = {};
    let playRequests = 0;
    const favoriteRequests = [];

    const document = {
        baseURI: 'https://example.test/',
        body: new FakeElement(),
        documentElement: new FakeElement(),
        scripts: [],
        getElementById(id) { return ids.get(id) || null; },
        querySelector() { return null; },
        querySelectorAll(selector) {
            if (selector === '[data-panel-tab]') return [...tabs, queueOpener];
            if (selector === '[data-action="show-panel"]') return [queueOpener];
            if (selector === '.it-player-panel-body') return [ids.get('itPanelNow'), ids.get('itPanelQueue')];
            if (selector === '#itInitialQueue li') return initialQueue;
            if (selector === '[data-play]') return pagePlayElements;
            if (selector === '[data-action="like"]') return [ids.get('itJourneyHeart')];
            if (selector === '[data-action="repeat"]') return [ids.get('itRepeat')];
            return [];
        },
        createElement() { const el = new FakeElement(); el.ownerDocument = this; return el; },
        addEventListener(name, callback) { (documentListeners[name] ||= []).push(callback); }
    };
    ids.forEach(element => { element.ownerDocument = document; });
    const sandbox = {
        document,
        localStorage,
        itPrefs: { read: () => ({ ...prefs }) },
        itCheckSessionExpired: () => false,
        itAnnounceStatus() { },
        addEventListener(name, callback) { (windowListeners[name] ||= []).push(callback); },
        dispatchEvent(event) { (windowListeners[event.type] || []).forEach(callback => callback(event)); },
        matchMedia() { return { matches: false }; },
        Audio: FakeAudio,
        Element: FakeElement,
        CustomEvent: class { constructor(type, options = {}) { this.type = type; this.detail = options.detail; } },
        URL, URLSearchParams, HTMLAudioElement: FakeAudio,
        fetch(url, options) {
            if (String(url).includes('togglelike')) {
                favoriteRequests.push({ url: String(url), options });
                return Promise.resolve({ ok: true, json: () => ({ data: { liked: true, count: 1, favoriteCount: 1 } }) });
            }
            playRequests++;
            return Promise.resolve({ ok: true, status: 204, type: 'basic' });
        },
        setInterval() { return 1; },
        clearInterval() { },
        setTimeout() { return 1; },
        clearTimeout() { },
        console
    };
    sandbox.window = sandbox;
    vm.runInNewContext(likesSource, sandbox, { timeout: 1000 });
    vm.runInNewContext(playerSource, sandbox, { timeout: 1000 });

    return {
        sandbox,
        player: sandbox.itPlayer,
        playTrack: sandbox.itPlayTrack,
        audio,
        elements: ids, document, favoriteRequests,
        navigate() { sandbox.dispatchEvent({ type: 'it:init-page' }); },
        localStorage,
        dispatchDocumentPlay(target) { (documentListeners.play || []).forEach(callback => callback({ target })); },
        playRequests: () => playRequests,
        key(target, key) {
            const event = { target, key, preventDefault() { this.defaultPrevented = true; } };
            (documentListeners.keydown || []).forEach(callback => callback(event));
            return !!event.defaultPrevented;
        },
        click(target) {
            const event = { target, defaultPrevented: false, stopPropagation() {} };
            (documentListeners.click || []).forEach(callback => callback(event));
        }
    };
}

test('loads the Home queue but persists no favorite data', () => {
    const player = createPlayer({ queue: [{ id: 4, title: 'Track', artist: 'Artist', genre: 'OPM', liked: true, likes: 8 }] });

    assert.equal(player.player.getCurrentTrack().liked, true);
    const saved = JSON.parse(player.localStorage.getItem('it-player'));
    assert.deepEqual(JSON.parse(JSON.stringify(saved.queue[0])), {
        id: 4, title: 'Track', artist: 'Artist', genre: 'OPM', college: '', duration: 0, hasCover: false
    });
    assert.equal(Object.hasOwn(saved, 'playing'), false);
});

test('plays a track outside the restored queue through the persistent audio element', () => {
    const player = createPlayer({ queue: [{ id: 4, title: 'Track', artist: 'Artist' }] });

    player.playTrack(9, 'New track', 'New artist');

    assert.equal(player.player.getCurrentTrack().id, 9);
    assert.equal(player.audio.src, '/media/audio/9');
    assert.equal(player.audio.playCalls, 1);
});

test('plays a track in the supplied context order', () => {
    const player = createPlayer({ queue: [
        { id: 4, title: 'First', artist: 'Artist' },
        { id: 5, title: 'Second', artist: 'Artist' },
        { id: 6, title: 'Third', artist: 'Artist' }
    ] });

    player.player.playTrack(5, [6, 5, 4]);

    assert.deepEqual(JSON.parse(JSON.stringify(player.player.getState().queue.map(track => track.id))), [6, 5, 4]);
    assert.equal(player.player.getCurrentTrack().id, 5);
});

test('records a play after 30 seconds of playback, but not in a private session', () => {
    const normal = createPlayer({ queue: [{ id: 4, title: 'Track', artist: 'Artist' }] });
    normal.player.playTrack(4, 'Track', 'Artist');
    normal.audio.dispatch('playing');
    for (let second = 1; second < 30; second++) {
        normal.audio.currentTime = second;
        normal.audio.dispatch('timeupdate');
    }
    assert.equal(normal.playRequests(), 0);
    normal.audio.currentTime = 30;
    normal.audio.dispatch('timeupdate');
    assert.equal(normal.playRequests(), 1);

    const privateSession = createPlayer({ queue: [{ id: 4, title: 'Track', artist: 'Artist' }], prefs: { priv: '1' } });
    privateSession.player.playTrack(4, 'Track', 'Artist');
    privateSession.audio.dispatch('playing');
    for (let second = 1; second <= 35; second++) {
        privateSession.audio.currentTime = second;
        privateSession.audio.dispatch('timeupdate');
    }
    assert.equal(privateSession.playRequests(), 0);
});

test('a favorite click never reaches the player playback handler', () => {
    const player = createPlayer({ queue: [{ id: 4, title: 'Track', artist: 'Artist' }] });
    const likeButton = new FakeElement();
    likeButton.dataset = { trackId: '4', likeUrl: '/tracks/togglelike?id=4' };
    likeButton.closest = selector => selector === '.tt-like' ? likeButton : null;

    player.click(likeButton);

    assert.equal(player.audio.playCalls, 0);
});

test('scrubbing updates playback position and elapsed time, then follows playback time', () => {
    const player = createPlayer({ queue: [{ id: 4, title: 'Track', artist: 'Artist' }] });
    const seek = player.elements.get('itSeek');

    seek.value = '50';
    seek.dispatch('input');

    assert.equal(player.audio.currentTime, 90);
    assert.equal(player.elements.get('itTime').textContent, '1:30');
    assert.equal(player.elements.get('itDur').textContent, '3:00');
    assert.equal(seek.getAttribute('aria-valuetext'), '1:30 of 3:00');

    seek.dispatch('change');
    player.audio.currentTime = 100;
    player.audio.dispatch('timeupdate');

    assert.equal(seek.value, String(100 / 180 * 100));
    assert.equal(player.elements.get('itTime').textContent, '1:40');
});

test('repeat all and one are active and visually distinct from repeat off', () => {
    const player = createPlayer({ queue: [{ id: 4, title: 'Track', artist: 'Artist' }] });
    const repeat = player.elements.get('itRepeat');
    repeat.closest = selector => selector === '[data-action]' ? repeat : null;

    player.click(repeat);
    assert.equal(repeat.getAttribute('data-repeat-mode'), 'all');
    assert.equal(repeat.getAttribute('aria-pressed'), 'true');
    assert.equal(repeat.classList.values.has('on'), true);

    player.click(repeat);
    assert.equal(repeat.getAttribute('data-repeat-mode'), 'one');
    assert.equal(repeat.textContent, '↻¹');
    assert.equal(repeat.classList.values.has('on'), true);

    player.click(repeat);
    assert.equal(repeat.getAttribute('data-repeat-mode'), 'off');
    assert.equal(repeat.getAttribute('aria-pressed'), 'false');
    assert.equal(repeat.classList.values.has('on'), false);
});

test('clicking the fifth journey stop plays the fifth queue track', () => {
    const player = createPlayer({ queue: [1, 2, 3, 4, 5].map(id => ({ id, title: 'Track ' + id, artist: 'Artist' })) });
    const stops = player.elements.get('itStops').children[0].children[1].children;

    stops[4].dispatch('click');

    assert.equal(player.player.getState().index, 4);
    assert.equal(player.player.getCurrentTrack().id, 5);
});

test('tracks available on the current page can be added to the queue', () => {
    const player = createPlayer({
        queue: [{ id: 4, title: 'Current', artist: 'Artist' }],
        pageTracks: [{ id: 9, title: 'New track', artist: 'Other artist', genre: 'OPM', hasCover: true }]
    });
    const addButton = player.elements.get('itQueue').children[1].children[1].children[0].children[1];

    addButton.dispatch('click');

    assert.deepEqual(JSON.parse(JSON.stringify(player.player.getState().queue.map(track => track.id))), [4, 9]);
    assert.equal(player.localStorage.getItem('it-player') !== null, true);

    player.elements.get('itStops').children[0].children[1].children[1].dispatch('click');
    assert.equal(player.player.getCurrentTrack().id, 9);
});

test('journey windows keep absolute stop numbers, progress and keyboard focus', () => {
    for (const length of [1, 3, 5, 20]) {
        const queue = Array.from({ length }, (_, i) => ({ id: i + 1, title: 'Song ' + (i + 1) }));
        const { player, elements, document } = createPlayer({ queue });
        for (const index of [0, Math.floor(length / 2), length - 1]) {
            player.playTrack(index + 1);
            const inner = elements.get('itStops').children[0];
            const stops = inner.children.at(-1).children.filter(b => b.getAttribute('data-queue-index') !== null);
            const start = Math.max(0, Math.min(index - 2, length - 5));
            const expected = Array.from({ length: Math.min(5, length) }, (_, i) => start + i);
            assert.deepEqual(stops.map(b => Number(b.getAttribute('data-queue-index'))), expected);
            assert.equal(stops[index - start].getAttribute('aria-current'), 'true');
            assert.match(stops[index - start].getAttribute('aria-label'), new RegExp('Stop ' + (index + 1) + '$'));
            const legs = stops.length - (start + stops.length === length ? 0 : 1);
            assert.equal(inner.children[0].children[0].style.width, (index - start) / legs * 100 + '%');
            const first = stops[0];
            first.focus();
            first.dispatch('click');
            assert.equal(player.getCurrentTrack().id, start + 1);
            assert.equal(document.activeElement.getAttribute('data-queue-index'), String(start));
            assert.ok(elements.get('itStops').contains(document.activeElement));
        }
    }
});

test('LED uses track college and duration from other pages and survives navigation and reload', () => {
    const app = createPlayer({ queue: [{ id: 1, title: 'One', artist: 'A', genre: 'Pop', college: 'CCIS', duration: 74 }],
        pageTracks: [{ id: 8, title: 'Eight', artist: 'B', genre: 'Rock', college: 'CAL', duration: 151 }] });
    assert.equal(app.elements.get('itTickerSub').textContent, 'A · CCIS · 1:14');
    app.audio.duration = NaN;
    app.player.playTrack(8, [8]);
    assert.equal(app.elements.get('itTickerSub').textContent, 'B · CAL · 2:31');

    app.elements.set('itTicker', new FakeElement());
    app.elements.set('itTickerSub', new FakeElement());
    app.navigate();
    assert.equal(app.audio.playCalls, 1);
    assert.equal(app.elements.get('itTicker').textContent, 'NOW PLAYING ► Eight');
    assert.equal(app.elements.get('itTickerSub').textContent, 'B · CAL · 2:31');

    const restored = createPlayer({ saved: JSON.parse(app.localStorage.getItem('it-player')) });
    assert.equal(restored.elements.get('itTicker').textContent, 'PAUSED ► Eight');
    assert.equal(restored.elements.get('itTickerSub').textContent, 'B · CAL · 2:31');
});

test('journey favorite uses the shared favorite request and updates its pressed state', async () => {
    const app = createPlayer({ queue: [{ id: 7, title: 'Seven' }] });
    const heart = app.elements.get('itJourneyHeart');
    heart.closest = selector => selector === '[data-action]' ? heart : null;
    app.click(heart);
    app.click(heart);
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(app.favoriteRequests.length, 1);
    assert.equal(new URL(app.favoriteRequests[0].url).searchParams.get('id'), '7');
    assert.equal(app.favoriteRequests[0].options.redirect, 'manual');
    assert.equal(heart.getAttribute('aria-pressed'), 'true');
    assert.equal(app.player.getCurrentTrack().liked, true);
});

test('panel tabs, queue rerenders and Escape maintain keyboard focus with shortcuts disabled', () => {
    const app = createPlayer({ queue: [{ id: 1, title: 'One' }, { id: 2, title: 'Two' }], prefs: { keyson: '0' } });
    const get = id => app.elements.get(id);
    const opener = get('queueOpener');
    const queueTab = get('itTabQueue');
    const nowTab = get('itTabNow');
    app.click(opener);
    assert.equal(app.document.activeElement, queueTab);
    assert.equal(opener.getAttribute('aria-expanded'), 'true');
    assert.equal(nowTab.tabIndex, -1);
    assert.equal(app.key(queueTab, 'ArrowLeft'), true);
    assert.equal(app.document.activeElement, nowTab);
    assert.equal(get('itPanelQueue').hidden, true);
    app.key(nowTab, 'End');
    const song = get('itQueue').querySelector('[data-queue-track="2"]');
    song.focus();
    song.dispatch('click');
    const current = get('itQueue').querySelector('[data-queue-track="2"]');
    assert.equal(app.document.activeElement, current);
    assert.equal(app.player.getCurrentTrack().id, 2);
    app.key(current, 'Escape');
    assert.equal(app.document.activeElement, opener);
    assert.equal(get('itPlayerPanel').inert, true);
    assert.equal(opener.getAttribute('aria-expanded'), 'false');
});

test('automatic Now playing panel works off Discover and does not take keyboard focus', () => {
    const app = createPlayer({ prefs: { showpnl: '1' } });
    const opener = app.elements.get('queueOpener');
    opener.focus();
    app.playTrack(5, 'Five', 'Artist');
    app.audio.dispatch('playing');
    assert.equal(app.elements.get('itPlayerPanel').inert, false);
    assert.equal(app.elements.get('itTabNow').getAttribute('aria-selected'), 'true');
    assert.equal(app.document.activeElement, opener);
    app.click(opener);
    app.key(app.elements.get('itTabQueue'), 'Escape');
    app.audio.dispatch('playing');
    assert.equal(app.elements.get('itPlayerPanel').inert, true);
});

test('opening a release notification visits its artist and queues the song once without interrupting playback', async () => {
    const app = createPlayer({ queue: [{ id: 4, title: 'Current song' }] });
    const { sandbox } = app;
    const target = { kind: 'track', id: '9', title: 'New release', artist: 'Nova', college: 'CAL',
        duration: 190, genre: 'OPM', hasCover: true, liked: true, likes: 3, url: '/artists/nova' };
    const bell = new FakeElement();
    bell.querySelector = () => new FakeElement();
    app.elements.set('itNotificationBell', bell);
    const dialog = new FakeElement();
    const host = new FakeElement();
    dialog.querySelector = selector => selector === '[data-notification-host]' ? host : new FakeElement();
    dialog.close = () => { dialog.open = false; };
    app.elements.set('itNotificationDialog', dialog);
    const panel = new FakeElement();
    panel.dataset = { listUrl: '/notifications' };
    panel.isConnected = true;
    panel.closest = () => host;
    panel.querySelector = () => ({ value: 'test-token' });
    const button = new FakeElement();
    button.dataset = { notificationAction: 'open' };
    button.closest = selector => ({
        '[data-notification-panel]': panel,
        '[data-notification-action]': button,
        '[data-notification-id]': { dataset: { notificationId: '15' } }
    }[selector] || null);
    const visited = [];
    const requests = [];
    sandbox.location = new URL('https://example.test/');
    sandbox.itNavigate = url => visited.push(url);
    sandbox.fetch = async (url, options) => {
        requests.push([url, options]);
        return { ok: true, json: async () => ({ ok: true, data: { unreadCount: 0, target } }) };
    };
    const source = fs.readFileSync(path.join(__dirname, '..', 'wwwroot', 'js', 'notifications.js'), 'utf8');
    vm.runInNewContext(source, sandbox);
    app.playTrack(4, 'Current song');
    app.audio.currentTime = 73;
    const playCalls = app.audio.playCalls;

    for (let i = 0; i < 2; i++) {
        dialog.open = true;
        app.click(button);
        await new Promise(resolve => setImmediate(resolve));
    }

    assert.deepEqual(visited, ['https://example.test/artists/nova', 'https://example.test/artists/nova']);
    assert.ok(requests.every(([url, request]) => url === '/notifications/read' &&
        request.body.get('id') === '15' && request.body.get('open') === 'true'));
    assert.equal(app.audio.playCalls, playCalls);
    assert.equal(app.audio.currentTime, 73);
    assert.equal(app.player.getCurrentTrack().id, 4);
    const queue = app.player.getState().queue;
    assert.equal(queue.length, 2);
    assert.equal(queue[1].id, 9);
    assert.equal(queue[1].liked, true);
    assert.equal(queue[1].likes, 3);
});


test('blind audio and persistent player never play together', async () => {
    const player = createPlayer({ queue: [{ id: 4, title: 'Track', artist: 'Artist' }] });
    const blind = new FakeAudio();
    blind.id = 'itUnheardAudio';
    player.elements.set(blind.id, blind);
    player.player.togglePlay();
    assert.equal(player.audio.paused, false);
    await blind.play();
    player.dispatchDocumentPlay(blind);
    assert.equal(player.audio.paused, true);
    assert.equal(blind.paused, false);
    assert.equal(player.playRequests(), 0);
    player.player.togglePlay();
    player.dispatchDocumentPlay(player.audio);
    assert.equal(blind.paused, true);
    assert.equal(player.audio.paused, false);
});

const tracks = [1, 2, 3, 4, 5].map(id => ({ id, title: 'Song ' + id }));

test('shuffle follows the visible order once and stops, Previous retraces playback', () => {
    const app = createPlayer({ queue: tracks, prefs: { autoplay: '0' } });
    app.player.togglePlay();
    app.key(app.document.body, 's');
    const order = Array.from(app.player.getState().queue, t => t.id);
    assert.equal(new Set(order).size, tracks.length);
    app.player.next();
    app.player.previous();
    assert.equal(app.player.getCurrentTrack().id, 1);
    for (const id of order) {
        assert.equal(app.player.getCurrentTrack().id, id);
        app.audio.dispatch('ended');
    }
    assert.equal(app.player.isPlaying(), false);
    app.key(app.document.body, 's');
    assert.deepEqual(Array.from(app.player.getState().queue, t => t.id), [1,2,3,4,5]);
});

test('restores position, volume and mute on explicit Play only', () => {
    const app = createPlayer({ queue: tracks });
    app.player.togglePlay();
    app.audio.currentTime = 75;
    const volume = app.elements.get('itVolume');
    volume.value = '0.28';
    volume.dispatch('input');
    app.key(app.document.body, 'm');
    app.audio.pause();
    const restored = createPlayer({ saved: JSON.parse(app.localStorage.getItem('it-player')) });
    assert.equal(restored.audio.playCalls, 0);
    restored.player.togglePlay();
    restored.audio.dispatch('loadedmetadata');
    assert.equal(restored.audio.currentTime, 75);
    assert.equal(restored.audio.volume, 0.28);
    assert.equal(restored.audio.muted, true);
    restored.player.next();
    assert.equal(JSON.parse(restored.localStorage.getItem('it-player')).index, 1);
});

test('private sessions never persist queue or position', () => {
    const app = createPlayer({ queue: tracks, prefs: { priv: '1' } });
    app.player.togglePlay();
    app.player.next();
    app.audio.pause();
    assert.equal(app.localStorage.getItem('it-player'), null);
});

test('TC-64 the skip explanation survives buffering on the next playable song', () => {
    const app = createPlayer({ queue: tracks.slice(0, 2) });
    app.elements.set('itPlaybackNotice', new FakeElement());
    const message = new FakeElement();
    app.elements.set('itPlaybackMessage', message);
    app.player.togglePlay();
    app.audio.error = { code: 4 };
    app.audio.dispatch('error');
    assert.equal(app.player.getCurrentTrack().id, 2);
    assert.match(message.textContent, /Skipped.*unavailable/);
    app.audio.error = null;
    app.audio.dispatch('waiting');
    assert.equal(app.player.getPlaybackFlow(), 'waiting');
    app.audio.dispatch('playing');
    assert.equal(app.player.getPlaybackFlow(), 'playing');
    assert.match(message.textContent, /Skipped.*unavailable/);
});

test('unavailable tracks skip even under repeat one and a broken queue stops', () => {
    const app = createPlayer({ queue: tracks.slice(0, 2), prefs: { rep: '2' } });
    app.player.togglePlay();
    app.audio.error = {code: 4};
    app.audio.dispatch('error');
    assert.equal(app.player.getCurrentTrack().id, 2);
    app.audio.dispatch('error');
    assert.equal(app.player.isPlaying(), false);
    assert.equal(app.audio.playCalls, 2);
});

test('Play next, edits, multi-remove and undo leave the active audio alone', () => {
    const { player, audio } = createPlayer({ queue: tracks });
    player.togglePlay();
    audio.currentTime = 22;
    player.appendTracks([tracks[4]], true);
    assert.deepEqual(Array.from(player.getState().queue, t => t.id), [1,5,2,3,4]);
    player.moveTrack(1, 2);
    player.removeTracks([2, 4]);
    assert.equal(player.getCurrentTrack().id, 1);
    assert.equal(audio.currentTime, 22);
    assert.equal(audio.playCalls, 1);
    player.undoQueue();
    assert.deepEqual(Array.from(player.getState().queue, t => t.id), [5,2,1,3,4]);
    player.removeTracks(tracks.map(t => t.id));
    assert.equal(player.isPlaying(), false);
    assert.equal(player.getCurrentTrack(), null);
    player.undoQueue();
    assert.equal(player.getCurrentTrack().id, 1);
});

test('expanded controls remember speed and end-of-song sleep overrides looping and repeat', () => {
    const { player, elements, audio, localStorage } = createPlayer({ queue: [{id: 1}, {id: 2}], prefs: {rep: '2'} });
    player.togglePlay();
    const speed = elements.get('itSpeed');
    speed.value = '1.5';
    speed.dispatch('change');
    assert.equal(audio.playbackRate, 1.5);
    assert.equal(JSON.parse(localStorage.getItem('it-player')).speed, 1.5);

    audio.currentTime = 10;
    const loop = elements.get('itLoop');
    loop.dispatch('click');
    player.seekBy(15);
    loop.dispatch('click');
    assert.equal(audio.currentTime, 10);
    assert.equal(loop.textContent, 'Clear loop');
    const sleep = elements.get('itSleep');
    sleep.value = '-1';
    sleep.dispatch('change');
    assert.equal(loop.textContent, 'Set loop start');
    audio.dispatch('ended');
    assert.equal(player.isPlaying(), false);
    assert.equal(audio.playCalls, 1);
    assert.equal(sleep.value, '0');
});

function attachSession(app, userAgentData) {
    const handlers = {};
    const session = {
        setActionHandler(name, handler) {
            if (name === 'seekbackward') throw new Error('Unsupported');
            handlers[name] = handler;
        },
        setPositionState(value) { this.position = value; }
    };
    app.sandbox.navigator = {mediaSession: session, userAgentData};
    app.sandbox.MediaMetadata = class { constructor(fields) { Object.assign(this, fields); } };
    const script = fs.readFileSync(path.join(__dirname, '..', 'wwwroot', 'js', 'media-session.js'), 'utf8');
    vm.runInNewContext(script, app.sandbox);
    return { handlers, session };
}

test('system media controls track the active song, pause idempotently and clamp seeks', () => {
    const app = createPlayer({ queue: [{id: 1, title: 'First'}, {id: 2, title: 'Second'}] });
    const {handlers, session} = attachSession(app);
    assert.equal(session.metadata, null);
    handlers.play();
    handlers.play();
    assert.equal(app.audio.playCalls, 1);
    assert.equal(session.playbackState, 'playing');
    assert.equal(session.metadata.title, 'First');
    handlers.nexttrack();
    assert.equal(session.metadata.title, 'Second');
    handlers.seekto({seekTime: 300});
    assert.equal(session.position.position, 180);
    handlers.pause();
    handlers.pause();
    assert.equal(session.playbackState, 'paused');
    handlers.stop();
    assert.equal(session.position.position, 0);
});

test('Linux Chromium delegates relative offsets to native media without losing precise seeking', () => {
    const app = createPlayer({queue: [{id: 1}]});
    const {handlers, session} = attachSession(app, {
        platform: 'Linux', mobile: false, brands: [{brand: 'Chromium'}]
    });
    assert.equal(handlers.seekforward, undefined);
    handlers.play();
    handlers.seekto({seekTime: 2});
    assert.ok(Math.abs(session.position.position - 2) < 0.01);
    const other = createPlayer({queue: [{id: 1}]});
    const standard = attachSession(other);
    standard.handlers.play();
    standard.handlers.seekforward({seekOffset: 3});
    assert.equal(other.audio.currentTime, 3);
});

test('private listening redacts lock screen data and another tab pauses the old player', () => {
    const app = createPlayer({queue: [{id: 1, title: 'Secret'}], prefs: {priv: '1'}});
    const {handlers, session} = attachSession(app);
    handlers.play();
    assert.equal(session.metadata.title, 'IskolarTunes');
    assert.equal(session.metadata.artist, undefined);
    app.sandbox.dispatchEvent({type: 'storage', key: 'it-active-audio', newValue: '1'});
    assert.equal(app.audio.paused, true);
    assert.equal(app.localStorage.getItem('it-player'), null);
});

test('inactive tabs cannot overwrite a newer resume point on pagehide', () => {
    const app = createPlayer({queue: [{id: 1}]});
    app.player.play();
    app.player.yieldPlayback();
    app.localStorage.setItem('it-player', 'newer');
    app.sandbox.dispatchEvent({type: 'pagehide'});
    assert.equal(app.localStorage.getItem('it-player'), 'newer');
});

test('instrumental playback keeps the same queue item, seek and fallback', () => {
    const { player, audio } = createPlayer({ queue: tracks });
    player.play();
    audio.currentTime = 36;
    player.switchBacking(8);
    audio.currentTime = 0;
    audio.dispatch('loadedmetadata');
    assert.equal(audio.src, '/media/audio/8');
    assert.equal(player.getCurrentTrack().id, 1);
    assert.equal(audio.currentTime, 36);
    audio.dispatch('error');
    assert.equal(audio.src, '/media/audio/1');
    assert.equal(player.backing(), null);
    assert.equal(player.getCurrentTrack().id, 1);
});

test('room guests wait for the host at end of song and recover normal playback on leave', () => {
    const { player, audio } = createPlayer({ queue: tracks });
    player.followRoom(true);
    player.resumeQueue(tracks, 2, 21, true, 'Room');
    audio.dispatch('loadedmetadata');
    assert.equal(audio.currentTime, 21);
    audio.dispatch('ended');
    assert.equal(audio.paused, true);
    assert.equal(player.getCurrentTrack().id, 2);
    player.followRoom(false);
    player.play();
    audio.dispatch('ended');
    assert.equal(player.getCurrentTrack().id, 3);
});

test('private sessions reject remote queues and absent tracks are never substituted', () => {
    const privateApp = createPlayer({ queue: tracks, prefs: { priv: '1' } });
    assert.throws(() => privateApp.player.resumeQueue(tracks, 2, 0, true, 'Room'));
    const { player } = createPlayer({ queue: tracks });
    assert.throws(() => player.resumeQueue(tracks, 999, 0, true, 'Saved'));
    assert.equal(player.getCurrentTrack().id, 1);
});

test('data saver requests the protected audio route and defaults to the original', () => {
    const { player, audio } = createPlayer({ queue: tracks, prefs: { saver: '1' } });
    player.play();
    assert.equal(audio.src, '/media/audio/1?saver=true');
    audio.error = { code: 3 };
    audio.dispatch('error');
    assert.equal(audio.src, '/media/audio/1');
    assert.equal(player.getCurrentTrack().id, 1);
    const original = createPlayer({ queue: tracks });
    original.player.play();
    assert.equal(original.audio.src, '/media/audio/1');
});

test('repeat preserves the After Class icon in every mode', () => {
    const player = createPlayer({ queue: [{ id: 4, title: 'Track', artist: 'Artist' }] });
    const repeat = player.elements.get('itRepeat');
    repeat.setAttribute('data-ac-repeat', '');
    repeat.closest = selector => selector === '[data-action]' ? repeat : null;
    const icon = repeat.appendChild(new FakeElement());
    for (const mode of ['all', 'one', 'off']) {
        player.click(repeat);
        assert.equal(repeat.getAttribute('data-repeat-mode'), mode);
        assert.equal(repeat.children[0], icon);
    }
});

test('the jeep and the rail follow playback, paused seeks and the last leg', () => {
    const { player, elements, audio } = createPlayer({ queue: tracks.slice(0, 5) });
    const fill = () => elements.get('itStops').children[0].children[0].children[0];
    player.playTrack(4);
    audio.currentTime = 90;
    audio.dispatch('timeupdate');
    assert.equal(fill().style.width, '70%');
    assert.equal(fill().children[0].className, 'it-jeep');
    player.pause();
    assert.equal(fill().style.width, '70%');
    player.seekTo(45);
    assert.equal(fill().style.width, '65%');
    player.playTrack(5);
    player.seekTo(135);
    assert.equal(fill().style.width, '95%');
    player.seekTo(180);
    assert.equal(fill().style.width, '100%');
});

test('a solo track gets a destination and survives a partial page refresh', () => {
    const app = createPlayer({ queue: [{ id: 22, title: 'Solo' }] });
    app.player.togglePlay();
    app.player.seekTo(90);
    const host = new FakeElement();
    app.elements.set('itStops', host);
    app.navigate();
    const inner = host.children[0];
    assert.equal(inner.children[0].children[0].style.width, '50%');
    assert.equal(inner.children[1].children[1].className, 'it-stop ac-terminal');
    app.audio.duration = NaN;
    app.audio.dispatch('durationchange');
    assert.equal(inner.children[0].children[0].style.width, '0%');
});

// Exercise the same delegated controls used by the persistent player.
function queueControls() {
    const app = createPlayer({ queue: tracks });
    const filter = new FakeElement();
    filter.ownerDocument = app.document;
    app.elements.set('itQueueFilter', filter);
    app.elements.set('itQueueCount', new FakeElement());
    const rows = () => app.elements.get('itQueue').children[0]?.children || [];
    const inputs = () => rows().map(row => row.children[1].children[0]);
    const originalQuery = app.document.querySelectorAll;
    app.document.querySelectorAll = selector => {
        if (selector === '#itQueue [data-queue-id]') return rows();
        if (selector === '#itQueue input:checked') return inputs().filter(input => input.checked);
        return originalQuery(selector);
    };
    return {
        ...app, filter,
        order: () => Array.from(app.player.getState().queue, t => t.id),
        select(...ids) {
            for (const id of ids) {
                const input = inputs().find(el => Number(el.value) === id);
                input.checked = true;
                input.dispatch('change');
            }
        },
        press(op) {
            const button = new FakeElement();
            button.dataset.queueOp = op;
            button.closest = selector => selector === '[data-queue-op]' ? button : null;
            app.click(button);
        }
    };
}

test('the queue identifies filtered selections and cancellation keeps them checked', async () => {
    const app = queueControls();
    app.filter.value = 'song 2';
    app.select(2, 4);
    assert.equal(app.elements.get('itQueueCount').textContent, '1 of 5 shown · 2 selected · 1 hidden');
    let prompt;
    app.sandbox.itFeedback = { ask: async (title, text) => { prompt = text; return false; } };
    app.press('remove');
    await new Promise(resolve => setImmediate(resolve));
    assert.match(prompt, /Song 2.*Song 4/);
    assert.deepEqual(app.order(), [1,2,3,4,5]);
    assert.equal(app.document.querySelectorAll('#itQueue input:checked').length, 2);
    app.press('deselect');
    assert.equal(app.elements.get('itQueueCount').textContent, '1 of 5 shown');
    assert.equal(app.document.querySelectorAll('#itQueue input:checked').length, 0);
});

test('selected removal, full clear and undo respect the scope of the confirmed operation', async () => {
    const app = queueControls();
    app.select(2, 4);
    app.filter.value = 'song 2';
    const prompts = [];
    app.sandbox.itFeedback = { ask: async (title, text) => { prompts.push(text); return true; } };
    app.press('remove');
    await new Promise(resolve => setImmediate(resolve));
    assert.deepEqual(app.order(), [1,3,5]);
    app.press('undo');
    assert.deepEqual(app.order(), [1,2,3,4,5]);
    app.press('clear');
    await new Promise(resolve => setImmediate(resolve));
    assert.match(prompts[1], /5 songs/);
    assert.deepEqual(app.order(), []);
    app.press('undo');
    assert.deepEqual(app.order(), [1,2,3,4,5]);
});

test('a clear confirmation does not delete songs added while the dialog was open', async () => {
    const app = queueControls();
    let answer;
    app.sandbox.itFeedback = { ask: () => new Promise(resolve => { answer = resolve; }) };
    app.press('clear');
    app.player.addToQueue({ id: 6, title: 'New song' });
    answer(true);
    await new Promise(resolve => setImmediate(resolve));
    assert.deepEqual(app.order(), [1,2,3,4,5,6]);
});

test('Play next moves the selected songs and clears selection without replacing playback', () => {
    const app = queueControls();
    app.player.playTrack(1);
    const starts = app.audio.playCalls;
    app.select(4, 5);
    app.press('next');
    assert.deepEqual(app.order(), [1,4,5,2,3]);
    assert.equal(app.document.querySelectorAll('#itQueue input:checked').length, 0);
    assert.equal(app.audio.playCalls, starts);
    app.press('next');
    assert.deepEqual(app.order(), [1,4,5,2,3]);
});

test('turntable follows the active media and clears a stalled notice on pause', () => {
    const app = createPlayer({ queue: [{ id: 7 }] });
    const { elements, audio, player } = app;
    elements.set('itPlaybackNotice', new FakeElement());
    elements.set('itPlaybackMessage', new FakeElement());
    player.playTrack(7, [7]);
    assert.equal(player.getPlaybackFlow(), 'loading');
    audio.dispatch('playing');
    assert.equal(player.getPlaybackFlow(), 'playing');
    audio.dispatch('waiting');
    assert.equal(player.getPlaybackFlow(), 'waiting');
    assert.equal(elements.get('itPlaybackMessage').textContent, 'Buffering…');
    player.pause();
    assert.equal(player.getPlaybackFlow(), 'paused');
    assert.equal(elements.get('itPlaybackMessage').textContent, '');
    audio.dispatch('playing');
    assert.equal(player.getPlaybackFlow(), 'paused');
});

test('seeks alone cannot record a play and real listening can still record once', () => {
    const { player, audio, playRequests } = createPlayer({ queue: [{ id: 1 }] });
    player.playTrack(1, [1]);
    audio.readyState = 4;
    audio.dispatch('playing');
    for (let i = 0; i < 31; i++) {
        audio.dispatch('seeking');
        audio.currentTime++;
        audio.dispatch('timeupdate');
        audio.dispatch('seeked');
    }
    assert.equal(playRequests(), 0);
    for (let i = 0; i < 40; i++) {
        audio.currentTime++;
        audio.dispatch('timeupdate');
    }
    assert.equal(playRequests(), 1);
});

test('drag previews, cancel, commit and unknown duration preserve one transport', () => {
    const { player, audio, elements } = createPlayer({ queue: [{ id: 1 }] });
    player.playTrack(1, [1]);
    const range = elements.get('itSeek');
    range.dispatch('pointerdown');
    range.value = '50';
    range.dispatch('input');
    assert.equal(elements.get('itTime').textContent, '1:30');
    assert.equal(audio.currentTime, 0);
    range.dispatch('pointercancel', { type: 'pointercancel' });
    assert.equal(audio.currentTime, 0);
    range.dispatch('pointerdown');
    range.value = '25';
    range.dispatch('input');
    range.dispatch('pointerup');
    assert.equal(audio.currentTime, 45);
    assert.equal(audio.playCalls, 1);
    audio.duration = NaN;
    audio.dispatch('durationchange');
    assert.equal(range.disabled, true);
    assert.equal(elements.get('itDur').textContent, '—');
});

test('the route announces the media state while the same track buffers and recovers', () => {
    const { elements, player, audio } = createPlayer({ queue: [{ id: 7 }] });
    const status = new FakeElement();
    elements.set('acRouteStatus', status);
    player.playTrack(7, [7]);
    assert.equal(status.textContent, 'LOADING…');
    audio.dispatch('playing');
    assert.equal(status.textContent, 'NOW PLAYING');
    audio.dispatch('waiting');
    assert.equal(status.textContent, 'BUFFERING…');
    audio.dispatch('playing');
    assert.equal(status.textContent, 'NOW PLAYING');
    audio.pause();
    assert.equal(status.textContent, 'PAUSED');
});

test('clearing the route removes the false stop count and makes Undo reachable', () => {
    const { elements, player } = createPlayer({ queue: [{ id: 7 }] });
    for (const id of ['acRouteStatus', 'iskoExpress', 'acRouteNumber', 'acRouteEmpty', 'acRouteUndo'])
        elements.set(id, new FakeElement());
    player.removeTracks([7]);
    assert.equal(elements.get('acRouteNumber').textContent, '');
    assert.equal(elements.get('acRouteEmpty').hidden, false);
    assert.equal(elements.get('acRouteUndo').hidden, false);
    elements.get('acRouteUndo').onclick();
    assert.equal(player.getCurrentTrack().id, 7);
    assert.equal(elements.get('acRouteNumber').textContent, 'Stop 1 of 1');
    assert.equal(elements.get('acRouteEmpty').hidden, true);
});

test('settings and native media controls retain their own keyboard input', () => {
    const app = createPlayer({ queue: [{ id: 7 }], prefs: { keyson: '1' } });
    for (const tagName of ['AUDIO', 'VIDEO']) assert.equal(app.key({ tagName }, ' '), false);
    const setting = { tagName: 'DIV', closest: selector => selector.includes('.st-frame') ? {} : null };
    assert.equal(app.key(setting, ' '), false);
    assert.equal(app.audio.playCalls, 0);
});

test('Express shows the actual upcoming song on narrow routes and handles the final stop', () => {
    const app = createPlayer({ queue: [{id:1,title:'Main Building'}, {id:2,title:'Lagoon'}] });
    const label = new FakeElement();
    app.elements.set('auNextStop', label);
    app.player.playTrack(1, [1,2]);
    assert.equal(label.textContent, 'Lagoon');
    app.player.playTrack(2, [1,2]);
    assert.equal(label.textContent, 'End of ride');
    app.player.removeTracks([1,2]);
    assert.equal(label.textContent, '');
});

test('selection hides destructive whole-queue actions until deselected', () => {
    const app = queueControls();
    const manage = new FakeElement();
    manage.open = true;
    manage.querySelector = () => new FakeElement();
    app.elements.set('itQueueManage',manage);
    app.select(1,3);
    assert.equal(manage.hidden,true);
    assert.equal(manage.open,false);
    app.press('deselect');
    assert.equal(manage.hidden,false);
    assert.deepEqual(app.order(),[1,2,3,4,5]);
});

test('a database outage keeps the current track and resumes at the saved position', async () => {
    const app = createPlayer({ queue: tracks });
    app.sandbox.itDatabaseUnavailable = async () => true;
    let retry;
    app.sandbox.setTimeout = (fn, ms) => { if (ms === 10000) retry = fn; return 1; };
    app.player.play();
    app.audio.currentTime = 42;
    app.audio.error = {code: 4};
    app.audio.dispatch('error');
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(app.player.getCurrentTrack().id, 1);
    app.audio.error = null;
    retry();
    app.audio.dispatch('loadedmetadata');
    assert.equal(app.audio.currentTime, 42);
    assert.equal(app.player.getCurrentTrack().id, 1);
});

test('manual pause cancels an unresolved database recovery check', async () => {
    const app = createPlayer({ queue: tracks });
    let confirm;
    app.sandbox.itDatabaseUnavailable = () => new Promise(resolve => { confirm = resolve; });
    app.player.play();
    app.audio.error = {code: 4};
    app.audio.dispatch('error');
    app.player.pause();
    confirm(false);
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(app.player.getCurrentTrack().id, 1);
    assert.equal(app.audio.playCalls, 1);
});

test('mini player shares the dock volume and mute state without restarting audio', () => {
    const app = createPlayer({ queue: [{ id: 1, title: 'Test' }] });
    const { player, audio, sandbox } = app;
    player.togglePlay();
    audio.currentTime = 32;
    let sound;
    sandbox.addEventListener('player:sound', e => { sound = e.detail; });
    player.setVolume(0.35);
    player.toggleMute();
    assert.equal(audio.volume, 0.35);
    assert.equal(audio.muted, true);
    assert.equal(app.elements.get('itVolume').value, '0.35');
    assert.deepEqual({ ...sound }, { volume: 0.35, muted: true });
    app.key(app.document.body, 'm');
    assert.equal(sound.muted, false);
    player.setVolume(NaN);
    assert.equal(player.getControls().volume, 0.35);
    assert.equal(audio.currentTime, 32);
    assert.equal(audio.playCalls, 1);
});

test('mini player actions use the current queue, favorite request and repeat mode', async () => {
    const app = createPlayer({ queue: [{ id: 7 }, { id: 8 }] });
    const { player } = app;
    player.next();
    player.toggleShuffle();
    assert.equal(player.getControls().shuffle, true);
    assert.equal(player.getCurrentTrack().id, 8);
    for (const [repeat, mode] of [['1', 'all'], ['2', 'one'], ['0', 'off']]) {
        player.toggleRepeat();
        assert.equal(player.getControls().repeat, repeat);
        assert.equal(app.elements.get('itRepeat').getAttribute('data-repeat-mode'), mode);
    }
    player.toggleFavorite();
    player.toggleFavorite();
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(app.favoriteRequests.length, 1);
    assert.equal(new URL(app.favoriteRequests[0].url).searchParams.get('id'), '8');
    assert.equal(player.getCurrentTrack().liked, true);
    assert.equal(app.audio.playCalls, 1);
});

test('QA-Q01 and QA-Q02 continue from a checkpoint once, then save the advancing playhead', () => {
    for (const id of [1, 2]) {
        const { player, audio, localStorage } = createPlayer({ queue: tracks });
        player.play();
        audio.dispatch('loadedmetadata');
        player.resumeQueue(tracks, id, 42, true, 'Saved queue');
        if (id === 2) audio.dispatch('loadedmetadata');
        assert.equal(audio.currentTime, 42);
        audio.currentTime = 63;
        audio.dispatch('timeupdate');
        assert.equal(player.checkpoint(), 63);
        assert.equal(JSON.parse(localStorage.getItem('it-player')).seconds, 63);
    }
});

test('QA-Q03 undo restores the active timestamp after clearing all tracks', async () => {
    const app = queueControls();
    app.sandbox.itFeedback = { ask: async () => true };
    app.player.play();
    app.audio.currentTime = 39;
    app.press('clear');
    await new Promise(resolve => setImmediate(resolve));
    assert.deepEqual(app.order(), []);
    app.press('undo');
    app.audio.dispatch('loadedmetadata');
    assert.equal(app.player.checkpoint(), 39);
    assert.equal(app.player.getCurrentTrack().id, 1);
});

test('TC-59 setting a loop while seeking waits for the active seek and respects cancellation', () => {
    for (const cancel of ['none', 'clear', 'sleep', 'next']) {
        const { player, audio, elements } = createPlayer({ queue: tracks });
        const loop = elements.get('itLoop');
        player.play();
        player.seekTo(1);
        loop.dispatch('click');
        audio.seeking = true;
        player.seekTo(2.5);
        loop.dispatch('click');
        assert.equal(audio.currentTime, 2.5);
        if (cancel === 'clear') loop.dispatch('click');
        if (cancel === 'sleep') {
            const sleep = elements.get('itSleep');
            sleep.value = '-1';
            sleep.dispatch('change');
        }
        if (cancel === 'next') {
            player.next();
            audio.currentTime = 7;
        }
        audio.seeking = false;
        audio.dispatch('seeked');
        assert.equal(audio.currentTime, cancel === 'none' ? 1 : cancel === 'next' ? 7 : 2.5);
    }
});

test('QA-Q04 and QA-Q07 end-of-song sleep wins in either loop order', () => {
    for (const sleepFirst of [true, false]) {
        const { player, audio, elements } = createPlayer({ queue: tracks, prefs: { rep: '2' } });
        const sleep = elements.get('itSleep');
        const loop = elements.get('itLoop');
        player.play();
        sleep.value = '-1';
        if (sleepFirst) sleep.dispatch('change');
        audio.currentTime = 1;
        loop.dispatch('click');
        audio.currentTime = 24;
        loop.dispatch('click');
        if (!sleepFirst) sleep.dispatch('change');
        else assert.equal(audio.currentTime, 24);
        audio.dispatch('ended');
        assert.equal(player.isPlaying(), false);
        assert.equal(audio.playCalls, 1);
        assert.equal(sleep.value, '0');
    }
});

test('QA-Q05 a new list replaces both song and source, including the playlist identity', () => {
    const { player, audio, localStorage } = createPlayer({ queue: tracks });
    player.playList(tracks, 1, 'Same', false, '42');
    assert.equal(player.sourcePlaylist(), '42');
    const copy = createPlayer({ saved: JSON.parse(localStorage.getItem('it-player')) });
    assert.equal(copy.player.sourcePlaylist(), '42');
    player.playList(tracks.slice(2), 0, 'New list');
    assert.equal(player.source(), 'New list');
    assert.equal(player.sourcePlaylist(), null);
    assert.equal(audio.src, '/media/audio/3');
});

test('QA-Q06 invalid stored positions restart at zero on Play and on Continue', () => {
    const { player, audio } = createPlayer({ saved: { queue: tracks, index: 0, seconds: 999 } });
    player.play();
    audio.dispatch('loadedmetadata');
    assert.equal(player.checkpoint(), 0);
    player.resumeQueue(tracks, 1, 999, true, 'Saved queue');
    assert.equal(player.checkpoint(), 0);
});

test('QA-H01 and QA-H02 total duration rounds up while elapsed seconds round down', () => {
    const { player, elements, audio } = createPlayer({ queue: tracks });
    player.play();
    for (const [seconds, label] of [[238.2, '3:59'], [238, '3:58'], [59.9, '1:00']]) {
        audio.duration = seconds;
        audio.currentTime = 23.8;
        audio.dispatch('durationchange');
        assert.equal(elements.get('itDur').textContent, label);
        assert.equal(elements.get('itTime').textContent, '0:23');
        assert.equal(elements.get('itSeek').getAttribute('aria-valuetext'), '0:23 of ' + label);
    }
});

test('QA-F01 and QA-F02 play controls and row hearts agree after a favorite change', () => {
    const { player, document, sandbox } = createPlayer({ queue: tracks });
    const heart = new FakeElement();
    heart.dataset.trackId = '1';
    const play = new FakeElement({ 'data-play': '1', 'data-liked': '0' });
    play.dataset = new Proxy({}, { set(_, key, value) { play.setAttribute('data-' + key, value); return true; } });
    const query = document.querySelectorAll;
    document.querySelectorAll = key => key === '.tt-like' ? [heart] : key === '[data-play="1"]' ? [play] : query(key);
    document.querySelector = key => key === '.tt-like[data-track-id="1"]' ? heart : null;
    for (const liked of [true, false]) {
        sandbox.dispatchEvent({type:'favorite:changed', detail: { trackId: 1, liked, count: Number(liked) }});
        assert.equal(heart.getAttribute('aria-pressed'), String(liked));
        assert.equal(play.getAttribute('data-liked'), liked ? '1' : '0');
        const track = player.trackFromElement(1, play);
        player.playList([track], 0, 'Trending');
        assert.equal(player.getCurrentTrack().liked, liked);
        assert.equal(player.trackFromElement(1, new FakeElement()).liked, liked);
    }
});

const roomScript = fs.readFileSync(path.join(__dirname, '..', 'wwwroot', 'js', 'together.js'), 'utf8');
const settleRoom = () => new Promise(resolve => setImmediate(resolve));

function roomPlayer(state, age, defer = false) {
    const app = createPlayer({queue: tracks});
    const { player, elements, sandbox } = app;
    const page = new FakeElement();
    const controls = new Map();
    const find = name => {
        if (!controls.has(name)) controls.set(name, new FakeElement());
        return controls.get(name);
    };
    page.querySelector = find;
    page.dataset.base = '/Together/';
    elements.set('itTogether', page);
    elements.get('itPersistentPlayer').querySelector = () => ({value: 'fixture'});
    find('[data-code]').value = 'A'.repeat(32);
    const room = { state, age };
    sandbox.AbortSignal = AbortSignal;
    sandbox.fetch = async url => ({ ok: true, json: async () => ({
        ok: true, data: url.endsWith('Follow') ? room : { revision: '00000000-0000-0000-0000-000000000000' }
    }) });
    let tick, finish;
    sandbox.setTimeout = (fn, ms) => { if (ms === 3000) tick = fn; return 1; };
    player.resolveTracks = async ids => {
        if (defer) await new Promise(resolve => { finish = resolve; });
        return tracks.filter(t => ids.includes(t.id));
    };
    vm.runInNewContext(roomScript, sandbox);
    app.navigate();
    return {
        ...app, room, tick: () => tick(), finish: () => finish(),
        action: sync => page.onclick({ target: { closest: () => ({dataset: {sync}}) } }),
        status: () => find('[data-room]').textContent
    };
}

test('QA-R01 and QA-R02 a room applies host time and speed on entry and on later updates', async () => {
    for (const speed of [1, 2]) {
        const app = roomPlayer({ids: [1, 2], trackId: 1, seconds: 12, speed, playing: true}, 2);
        await app.action('join');
        await settleRoom();
        app.audio.dispatch('loadedmetadata');
        assert.match(app.status(), /Following/);
        assert.equal(app.player.checkpoint(), 12 + 2 * speed);
        assert.equal(app.audio.playbackRate, speed);
        assert.equal(app.elements.get('itSpeed').value, String(speed));
        app.room.state.speed = 1.5;
        await app.tick();
        assert.equal(app.audio.playbackRate, 1.5);
        assert.equal(app.player.getPlaybackPosition().playbackRate, 1.5);
    }
});

test('QA-R03 leaving before metadata arrives never restores following or starts audio', async () => {
    const app = roomPlayer({ids:[2], trackId:2, seconds:4, speed:2, playing:true}, 1, true);
    await app.action('join');
    await settleRoom();
    await app.action('leave');
    app.finish();
    await settleRoom();
    assert.equal(app.status(), 'You left the room.');
    assert.equal(app.audio.playCalls, 0);
    assert.equal(app.player.getCurrentTrack().id, 1);
});

test('QA-R04 and QA-R05 stale or paused hosts pause and realign the guest', async () => {
    const app = roomPlayer({ids:[1], trackId:1, seconds:47, speed:1, playing:true}, 0);
    await app.action('join');
    await settleRoom();
    app.audio.dispatch('loadedmetadata');
    assert.equal(app.player.isPlaying(), true);
    app.room.age = 13;
    await app.tick();
    assert.match(app.status(), /Waiting/);
    assert.equal(app.audio.paused, true);
    app.room.age = 0;
    app.room.state.playing = false;
    app.room.state.seconds = 1;
    await app.tick();
    assert.equal(app.audio.currentTime, 1);
    assert.equal(app.audio.paused, true);
});
