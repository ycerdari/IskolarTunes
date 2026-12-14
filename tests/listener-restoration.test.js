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
        addEventListener() {}, getElementById: name => name === 'content' ? content : elements[name],
        querySelector: selector => elements[selector], querySelectorAll: () => []
    };
    class HTMLFormElement {}
    const app = {
        document, URL, URLSearchParams, HTMLFormElement, fetch, location, scrollY: 24,
        scrollTo() {}, dispatchEvent() {}, addEventListener(name, handler) { events[name] = handler; },
        Event: class {}, DOMParser: class { parseFromString() { return parsed; } },
        FormData: class { constructor(form) { return form.data; } },
        history: { replaceState() {}, pushState(_, __, href) { location.href = href; } },
        itFeedback: { startLoading() {}, notify(message) { throw Error(message); } }
    };
    app.window = app;
    vm.runInNewContext(read('wwwroot/js/site.js').split('// ===== Theme toggle')[0], app);
    return { app, visits, events, location, form: new HTMLFormElement() };
}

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

test('a capsule search refreshes songs alone, keeping the selected track and draft', async () => {
    const earlier = { value: '5' }, options = [{ value: '' }, { value: '8' }];
    const select = { value: '5', selectedOptions: [earlier], options: [earlier],
        replaceChildren(...rows) { this.options = rows; }, append(item) { this.options.push(item); }, focus() {} };
    const result = {}, hidden = {}, button = {}, field = { value: 'jazz' };
    const wrap = { querySelector: key => ({ '[data-capsule-options]': select, '[data-capsule-result]': result,
        '.tc-form input[name=q]': hidden })[key] };
    let requested;
    const { events, form, visits } = navigation(async url => {
        requested = url;
        return { ok: true, text: async () => '' };
    }, { querySelector: () => ({ options, children: options }) });
    Object.assign(form, {
        action: '/dedication-capsule/compose', method: 'get', isConnected: true, data: [['q', field.value]],
        matches: () => true, hasAttribute: name => name === 'data-capsule-search',
        closest: () => wrap, querySelector: selector => selector === '[name=q]' ? field : button,
        setAttribute() {}, removeAttribute() {}
    });
    events.submit({ target: form, preventDefault() {} });
    await settle();
    assert.equal(requested, 'https://example.test/dedication-capsule/compose?q=jazz');
    assert.equal(visits.length, 0);
    assert.deepEqual(select.options.map(row => row.value), ['', '8', '5']);
    assert.equal(select.value, '5');
    assert.equal(hidden.value, 'jazz');
    assert.equal(button.disabled, false);
    assert.match(result.textContent, /1 matching song/);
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
