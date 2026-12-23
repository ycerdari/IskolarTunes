const test = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const vm = require('node:vm');
const read = file => readFileSync(join(__dirname, '..', file), 'utf8');
const settle = () => new Promise(resolve => setImmediate(resolve));

test('both settings views use the shared shell and open in this tab', () => {
    for (const view of ['Index', 'Artist'])
        assert.match(read('Views/Settings/' + view + '.cshtml'), /Layout = "_SettingsLayout"/);
    assert.match(read('Views/Shared/_SettingsLayout.cshtml'), /"_PartialLayout" : "_Layout"/);
    assert.match(read('Views/Shared/_Layout.cshtml'), /<nav class="it-tabs"/);
    for (const name of ['Shared/_Layout', 'Shared/_LoginPartial', 'Artists/_ArtistProfile', 'Shared/_StudioAccount']) {
        const links = read('Views/' + name + '.cshtml').match(/<a [^>]*asp-controller="(?:Artist)?Settings"[^>]*>/g);
        assert.ok(links?.length, name);
        for (const link of links) assert.doesNotMatch(link, /target="_blank"/);
    }
});

test('partial Settings navigation binds photo controls once per visit', () => {
    let editor, mount, bindings = 0;
    const control = { addEventListener() { bindings++; }, querySelector: () => control };
    const page = () => ({ dataset: {}, querySelector: () => control, getAttribute: () => null });
    const document = { currentScript: { dataset: { partialPage: 'true' } },
        querySelector: () => editor, getElementById: () => null };
    editor = page();
    vm.runInNewContext(read('wwwroot/js/profile-photo.js'), {
        document, window: { addEventListener(type, listener) { if (type === 'it:init-page') mount = listener; } }
    });
    assert.equal(bindings, 0);
    mount();
    mount();
    assert.equal(bindings, 3);
    editor = null;
    mount();
    editor = page();
    mount();
    assert.equal(bindings, 6);
});

function navigation(fetch, parsed, elements = {}) {
    const location = new URL('https://example.test/');
    const visits = [], events = {}, content = {
        replaceChildren: (...nodes) => visits.push(nodes), querySelectorAll: () => [], querySelector: () => null
    };
    const document = {
        addEventListener(name, handler) { events[name] = handler; },
        getElementById: name => name === 'content' ? content : elements[name],
        querySelector: selector => elements[selector], querySelectorAll: () => []
    };
    class HTMLFormElement {}
    const app = {
        document, URL, URLSearchParams, HTMLFormElement, Element: class {}, AbortController, fetch, location, scrollY: 24,
        scrollTo() {}, dispatchEvent() {}, addEventListener(name, handler) { events[name] = handler; },
        Event: class {}, DOMParser: class { parseFromString() { return parsed; } },
        FormData: class { constructor(form) { return form.data; } },
        history: { replaceState() {}, pushState(_, __, href) { location.href = href; } },
        itFeedback: { startLoading() {}, notify(message) { throw Error(message); } }
    };
    app.window = app;
    vm.runInNewContext(read('wwwroot/js/site.js'), app);
    return { app, visits, events, location, form: new HTMLFormElement() };
}

test('repeated clicks share a pending read and a later visit can fetch again', async () => {
    const requests = [];
    const { app, events, visits } = navigation((url, options) =>
        new Promise(resolve => requests.push({ url, signal: options.signal, resolve })),
        { getElementById: () => ({ childNodes: ['page'] }), querySelectorAll: () => [] });
    const click = href => {
        const link = Object.assign(new app.Element(), { href, closest: () => link, hasAttribute: () => false });
        events.click({ target: link, button: 0, preventDefault() {} });
    };
    const response = { ok: true, headers: new Map(), text: async () => '' };
    for (let i = 0; i < 100; i++) click('/tracks');
    assert.equal(requests[0].signal.aborted, false);
    requests[0].resolve(response);
    await settle();
    assert.equal(requests.length, 1);
    assert.equal(visits.length, 1);
    click('/tracks');
    assert.equal(requests.length, 2);
    click('/library');
    click('/tracks');
    assert.equal(requests[1].signal.aborted, true);
    await settle();
    assert.equal(requests.length, 3);
    assert.equal(requests[2].url, 'https://example.test/tracks');
    requests[2].resolve(response);
    await settle();
    assert.equal(visits.length, 2);
});

test('only the latest pending destination replaces a slow listener page', async () => {
    const calls = [];
    let unblock;
    const gate = new Promise(resolve => { unblock = resolve; });
    const { app, visits, location } = navigation(async href => {
        calls.push(href);
        await gate;
        return { ok: true, headers: new Map(), text: async () => '' };
    }, { getElementById: () => ({ childNodes: ['page'] }), querySelectorAll: () => [] });
    app.itNavigate('/tracks');
    app.itNavigate('/search?q=a');
    app.itNavigate('/search?q=acoustic');
    unblock();
    await settle();
    assert.deepEqual(calls, ['https://example.test/tracks', 'https://example.test/search?q=acoustic']);
    assert.equal(location.search, '?q=acoustic');
    assert.equal(visits.length, 1);
});

test('a Smart Mix save conflict preserves the editor and focuses its recovery action', async () => {
    const warning = { hidden: true, focus() { this.focused = true; } };
    const { app, visits } = navigation(async () => ({ status: 409 }), null, {
        mixConflict: warning, '[data-save-mix]': { formAction: 'https://example.test/mixes/save' }
    });
    app.itNavigate('/mixes/save', { method: 'POST' });
    await settle();
    assert.equal(warning.hidden, false);
    assert.equal(warning.focused, true);
    assert.equal(visits.length, 0);
});

function songPicker(fetch) {
    let Picker;
    const customElements = { get: () => undefined, define: (name, ctor) => { Picker = ctor; } };
    vm.runInNewContext(read('wwwroot/js/track-picker.js'), {
        window: { customElements }, customElements, HTMLElement: class {}, URL, AbortController,
        document: { baseURI: 'https://example.test/', createElement: () => ({}) }, fetch, clearTimeout
    });
    const picker = new Picker();
    return Object.assign(picker, {
        dataset: {url:'/track-picker/songs?scope=capsule'}, search: {value:'jazz'},
        select: {value: '5', form: {letter:'Private draft'}},
        prev: {}, next: {}, status: {},
        results: { replaceChildren(...children) { this.children = children; }, setAttribute() {}, removeAttribute() {} }
    });
}

test('capsule search sends only the search query and preserves the song and letter', async () => {
    let requested;
    const picker = songPicker(async url => {
        requested = url;
        return { ok:true, json:async () => ({tracks:[], more:false}) };
    });
    await picker.load(1);
    assert.equal(requested, 'https://example.test/track-picker/songs?scope=capsule&search=jazz&page=1');
    assert.equal(picker.select.value,'5');
    assert.equal(picker.select.form.letter,'Private draft');
    assert.equal(picker.status.textContent,'No songs found');
    assert.equal(picker.next.disabled,true);
});

test('a slower old result cannot replace newer song choices', async () => {
    const calls = [];
    const picker = songPicker((url, options) => new Promise(resolve => calls.push({options,resolve})));
    const first = picker.load(1);
    picker.search.value = 'new';
    const next = picker.load(2);
    assert.equal(calls[0].options.signal.aborted,true);
    calls[1].resolve({ok:true,json:async () => ({tracks:[],more:true})});
    await next;
    calls[0].resolve({ok:true,json:async () => ({tracks:[],more:false})});
    await first;
    assert.equal(picker.page,2);
    assert.equal(picker.next.disabled,false);
});

test('song search retries the failed page and leaves selection untouched', async () => {
    let attempts = 0;
    const picker = songPicker(async () => ({ok: ++attempts > 1, json:async () => ({tracks:[],more:false})}));
    await picker.load(3);
    assert.equal(picker.status.textContent,'Songs unavailable.');
    await picker.results.children[0].onclick();
    assert.equal(picker.page,3);
    assert.equal(picker.select.value,'5');
});

function recoveryBanner() {
    const retry = {}, message = {}, dismiss = {};
    const banner = { hidden: true, focus() { this.focused = true; },
        querySelector: key => ({ '[data-retry]': retry, '[data-dismiss]': dismiss, '#sigMessage': message })[key] };
    return { banner, retry, message, dismiss };
}

test('failed page reads leave the current view intact and retry the original destination', async () => {
    const { banner, retry } = recoveryBanner();
    const calls = [];
    const { app, visits } = navigation(async (url, opts) => {
        calls.push([url, opts.method]);
        if (calls.length === 1) return { ok:false, status:503 };
        return { ok:true, headers:new Map(), text:async () => '' };
    }, { getElementById: () => ({childNodes:['recovered']}), querySelectorAll:()=>[] }, {sigRecovery:banner});
    app.itNavigate('/library/history?days=7');
    await settle();
    assert.equal(banner.hidden,false);
    assert.equal(retry.hidden,false);
    assert.equal(visits.length,0);
    retry.onclick();
    await settle();
    assert.deepEqual(calls, Array(2).fill(['https://example.test/library/history?days=7','GET']));
    assert.deepEqual(visits,[['recovered']]);
    assert.equal(banner.hidden,true);
});

test('a missing private playlist does not expose a retry or a previous server response', async () => {
    const { banner, message, retry } = recoveryBanner();
    const { app, visits } = navigation(async () => ({ status:404, ok:false }), null, {sigRecovery:banner});
    app.itNavigate('/Playlists/Details/42');
    await settle();
    assert.equal(retry.hidden,true);
    assert.match(message.textContent, /unavailable/);
    assert.equal(visits.length,0);
});

test('an uncertain write has no retry and a named decision is sent exactly once', async () => {
    const { banner, message, retry } = recoveryBanner();
    const writes = [];
    const { events, form, visits } = navigation(async (url,opts) => {
        writes.push([url,opts.method,opts.body.get('accept'),opts.body.get('id')]);
        return {ok:false,status:503};
    }, null, {sigRecovery:banner});
    Object.assign(form, {method:'post', action:'/collaborations/decide', matches:()=>true,
        data:new URLSearchParams('id=8'),dataset:{}});
    const submitter = {name:'accept', value:'false', disabled:false, getAttribute:()=>null,
        setAttribute(){}, removeAttribute(){}};
    events.submit({target:form,submitter,preventDefault(){}});
    assert.equal(submitter.disabled,true);
    await settle();
    assert.equal(submitter.disabled,false);
    assert.deepEqual(writes,[['https://example.test/collaborations/decide','POST','false','8']]);
    assert.equal(visits.length,0);
    assert.equal(retry.hidden,true);
    assert.equal(retry.onclick,null);
    assert.match(message.textContent,/confirm this change/);
});

test('native chapter navigation does not rebuild the page or clear forms', async () => {
    const { events, location, visits } = navigation(async () => { throw Error('unexpected fetch'); });
    location.hash = '#auRank';
    events.popstate();
    events.hashchange();
    location.hash = '';
    events.popstate();
    await settle();
    assert.equal(visits.length,0);
});

test('navigation destinations outside the app are not fetched as partial pages', async () => {
    let count=0;
    const {app}=navigation(async()=>{ count++; });
    app.itNavigate('https://external.example/path');
    await settle();
    assert.equal(count,0);
});
