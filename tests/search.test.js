const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

const source = fs.readFileSync(path.join(__dirname, '..', 'wwwroot', 'js', 'search.js'), 'utf8');
const searchController = fs.readFileSync(path.join(__dirname, '..', 'Controllers', 'SearchController.cs'), 'utf8');
const searchView = fs.readFileSync(path.join(__dirname, '..', 'Views', 'Search', 'Index.cshtml'), 'utf8');
const searchHistoryView = fs.readFileSync(path.join(__dirname, '..', 'Views', 'Search', 'History.cshtml'), 'utf8');
const layout = fs.readFileSync(path.join(__dirname, '..', 'Views', 'Shared', '_Layout.cshtml'), 'utf8');

class Element {
    constructor() {
        this.children = [];
        this.listeners = {};
        this.dataset = {};
        this.attributes = {};
        this.hidden = false;
        this.parentElement = { contains: () => true };
        this.value = '';
        this.href = '';
        this.textContent = '';
    }
    addEventListener(name, callback) { (this.listeners[name] ||= []).push(callback); }
    dispatch(name, event = {}) { (this.listeners[name] || []).forEach(callback => callback(event)); }
    setAttribute(name, value) { this.attributes[name] = String(value); }
    replaceChildren(...children) { this.children = children; }
    requestSubmit() {
        const event = { defaultPrevented: false, preventDefault() { this.defaultPrevented = true; } };
        this.dispatch('submit', event);
        return event;
    }
    appendChild(child) { this.children.push(child); }
}

function setupSearch(initialHistory = [], pathname = '/', listener = null) {
    const form = new Element();
    form.action = '/search';
    const input = new Element();
    const panel = new Element();
    const fullHistory = new Element();
    const empty = new Element();
    const nodes = new Map([
        ['itSearchForm', form], ['itSearchInput', input], ['itSearchHistory', panel],
        ['itSearchHistoryAll', fullHistory], ['itSearchHistoryEmpty', empty]
    ]);
    if (listener) nodes.set('itPersistentPlayer', { dataset: { listener } });
    const listeners = {};
    const localStorage = new Map([['it-search-history', JSON.stringify(initialHistory)]]);
    const timers = [];
    const document = {
        getElementById: id => nodes.get(id) || null,
        createElement: () => new Element(),
        addEventListener(name, callback) { (listeners[name] ||= []).push(callback); }
    };
    const window = {
        document,
        location: { href: 'https://example.test' + pathname, pathname },
        addEventListener(name, callback) { (listeners['window:' + name] ||= []).push(callback); },
        itNavigate(url, options, historyMode) { this.lastNavigation = { url, options, historyMode }; }
    };
    const sandbox = {
        document,
        window,
        localStorage: {
            getItem(key) { return localStorage.get(key) || null; },
            setItem(key, value) { localStorage.set(key, String(value)); }
        },
        URL,
        encodeURIComponent,
        setTimeout(callback) { timers.push(callback); return timers.length; },
        clearTimeout() { },
        console
    };
    vm.runInNewContext(source, sandbox, { timeout: 1000 });
    return { form, input, panel, fullHistory, empty, localStorage, timers, window };
}

test('explicit search uses a normal GET form and history rows are direct search links', () => {
    const formTag = layout.match(/<form id="itSearchForm"[^>]*>/)?.[0] || '';
    assert.match(formTag, /method="get"/);
    assert.doesNotMatch(formTag, /data-nav/);
    assert.match(searchHistoryView, /id="itSearchHistoryAll"/);
    assert.doesNotMatch(searchHistoryView, /data-nav/);
    assert.match(source, /link\.href = searchUrl\(query\)/);
});

test('search results expose server-side sort modes and preserve category state', () => {
    assert.match(searchController, /supportedSorts = new\[\] \{ "popular", "newest", "title" \}/);
    assert.match(searchController, /type == "genres" && sort == "newest"/);
    assert.match(searchView, /name="sort"/);
    assert.match(searchView, /asp-route-sort="@Model.Sort"/);
    assert.match(searchView, /Most played/);
    assert.match(searchView, /Newest/);
    assert.match(searchView, /A–Z/);
});

test('focus shows three recent searches followed by the all-history link', () => {
    const app = setupSearch(['fourth', 'third', 'second', 'first', 'THIRD']);
    app.input.dispatch('focus');

    assert.equal(app.panel.children.length, 4);
    assert.deepEqual(app.panel.children.slice(0, 3).map(item => item.textContent), ['fourth', 'third', 'second']);
    assert.equal(app.panel.children[3].textContent, 'See all history');
    assert.equal(app.panel.children[3].href, '/search/history');
});

test('selecting a recent query fills and submits the native search form', () => {
    const app = setupSearch(['saved query']);
    app.input.dispatch('focus');
    const submitEvent = app.panel.children[0].dispatch('click');

    assert.equal(app.input.value, 'saved query');
    assert.deepEqual(JSON.parse(app.localStorage.get('it-search-history')), ['saved query']);
});

test('submitting a query stores a distinct recent item and history links back to search', () => {
    const app = setupSearch(['NEW QUERY', 'older']);
    app.input.value = 'new query';
    const submitEvent = app.form.requestSubmit();

    assert.equal(submitEvent.defaultPrevented, false);
    assert.deepEqual(JSON.parse(app.localStorage.get('it-search-history')), ['new query', 'older']);
    app.window.location.pathname = '/search/history';
    app.window.location.href = 'https://example.test/search/history';
    app.window.dispatchEvent = () => { };
    const reload = setupSearch(JSON.parse(app.localStorage.get('it-search-history')), '/search/history');
    const historyLink = reload.fullHistory.children[0].children[0];
    assert.equal(historyLink.href, '/search?q=new+query');
    assert.equal(historyLink.attributes['aria-label'], 'Search again for new query');
    assert.equal(historyLink.children[1].textContent, 'new query');
    assert.equal(historyLink.children[2].textContent, 'Search again');
});

test('typing debounces result submission and clearing a result returns to Discover', () => {
    const app = setupSearch([], '/search');
    app.input.value = 'artist';
    app.input.dispatch('input');

    assert.equal(app.timers.length, 1);
    app.timers[0]();
    assert.equal(app.window.lastNavigation.url, '/search?q=artist');
    assert.equal(app.window.lastNavigation.historyMode, 'replace');
    // live results never write history by themselves...
    assert.equal(app.localStorage.get('it-search-history'), '[]');
    // ...only a search the person leaves alone does
    assert.equal(app.timers.length, 2);
    app.timers[1]();
    assert.equal(app.localStorage.get('it-search-history'), '["artist"]');

    app.input.value = '';
    app.input.dispatch('input');
    app.timers[2]();
    assert.equal(app.window.lastNavigation.url, '/');
    assert.equal(app.window.lastNavigation.historyMode, 'replace');
});

test('typing steps are replaced by the finished search instead of piling up', () => {
    const app = setupSearch([], '/search');
    for (const typed of ['idont', 'idontwanna']) {
        app.input.value = typed;
        app.input.dispatch('input');
        app.timers[app.timers.length - 1]();
        app.timers[app.timers.length - 1]();
    }
    assert.deepEqual(JSON.parse(app.localStorage.get('it-search-history')), ['idontwanna']);
});

test('an unrelated second search keeps the first one in history', () => {
    const app = setupSearch([], '/search');
    for (const typed of ['jazz', 'folk']) {
        app.input.value = typed;
        app.input.dispatch('input');
        app.timers[app.timers.length - 1]();
        app.timers[app.timers.length - 1]();
    }
    assert.deepEqual(JSON.parse(app.localStorage.get('it-search-history')), ['folk', 'jazz']);
});

test('search history stays with its listener and skips private searches', () => {
    const app = setupSearch(['other listener'], '/', 'current-listener');
    assert.equal(app.fullHistory.children.length, 0);
    app.input.value = 'public';
    app.form.requestSubmit();
    app.window.itPlayer = { isPrivate: () => true };
    app.input.value = 'private';
    app.form.requestSubmit();
    assert.deepEqual(JSON.parse(app.localStorage.get('it-search-history:current-listener')), ['public']);
    assert.deepEqual(JSON.parse(app.localStorage.get('it-search-history')), ['other listener']);
});

test('private search hides prior suggestions and cannot persist after the session ends', () => {
    const app = setupSearch(['previous']);
    let privateSession = true;
    app.window.itPlayer = { isPrivate: () => privateSession };
    app.input.dispatch('focus');
    assert.equal(app.panel.hidden, true);
    assert.equal(app.panel.children.length, 0);
    app.input.value = 'private query';
    app.input.dispatch('input');
    privateSession = false;
    app.timers.shift()();
    app.timers.shift()();
    app.input.dispatch('focus');
    assert.equal(app.panel.children[0].textContent, 'previous');
    assert.deepEqual(JSON.parse(app.localStorage.get('it-search-history')), ['previous']);
});

test('unfinished input method compositions do not start a search', () => {
    const app = setupSearch();
    app.input.value = 'a';
    app.input.dispatch('input', { isComposing: true });
    assert.equal(app.timers.length, 0);
    app.input.dispatch('input', { isComposing: false });
    assert.equal(app.timers.length, 1);
});
