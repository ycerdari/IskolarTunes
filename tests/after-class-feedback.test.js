const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

function load(file, context) {
    const source = fs.readFileSync(path.join(__dirname, '..', 'wwwroot', 'js', file), 'utf8');
    vm.runInNewContext(source, context, { filename: file });
}

function element() {
    const children = new Map();
    return {
        dataset: {}, attributes: {}, handlers: {}, hidden: true,
        classList: { add() {}, remove() {} },
        setAttribute(name, value) { this.attributes[name] = value; },
        removeAttribute(name) { delete this.attributes[name]; },
        addEventListener(name, fn) { this.handlers[name] = fn; },
        querySelector(selector) {
            if (!children.has(selector)) children.set(selector, element());
            return children.get(selector);
        },
        showModal() { this.open = true; },
        close(value) {
            this.open = false;
            if (value) this.returnValue = value;
            this.handlers.close?.();
        }
    };
}

function setup() {
    const window = element();
    const nodes = {};
    const document = {
        body: { append() {} },
        baseURI: 'https://example.test/',
        getElementById: id => nodes[id] ||= element(),
        querySelector: () => null,
        addEventListener(name, handler) { this[name] = handler; }
    };
    const timers = new Set();
    const context = {
        window, document, URL,
        setTimeout(fn) { timers.add(fn); return fn; },
        clearTimeout(fn) { timers.delete(fn); }
    };
    load('after-class-feedback.js', context);
    return { context, nodes, timers, feedback: window.itFeedback };
}

test('confirming submits the original button once, Escape and a detached form never submit', async () => {
    const { feedback, nodes } = setup();
    const form = { isConnected: true };
    const button = { form };
    let submissions = 0;
    function submit() {
        const event = { target: form, submitter: button, preventDefault() { this.defaultPrevented = true; } };
        const pending = feedback.confirmSubmit(event, 'Delete folder?', 'Your playlists stay.', 'Delete folder');
        if (!event.defaultPrevented) submissions++;
        return pending;
    }
    form.requestSubmit = original => { assert.equal(original, button); submit(); };
    let pending = submit();
    assert.equal(submissions, 0);
    nodes.acConfirm.close('accept');
    await pending;
    assert.equal(submissions, 1);
    pending = submit();
    nodes.acConfirm.close();
    await pending;
    pending = submit();
    form.isConnected = false;
    nodes.acConfirm.close('accept');
    await pending;
    assert.equal(submissions, 1);
});

test('loading stays hidden on fast requests and clears busy state on completion', () => {
    const { feedback, nodes, timers } = setup();
    feedback.startLoading()();
    assert.equal(timers.size, 0);
    assert.equal(nodes.acLoading.hidden, true);
    const done = feedback.startLoading();
    assert.equal(nodes.content.attributes['aria-busy'], 'true');
    for (const timer of timers) timer();
    assert.equal(nodes.acLoading.hidden, false);
    done();
    assert.equal(nodes.acLoading.hidden, true);
    assert.equal(nodes.content.attributes['aria-busy'], undefined);
});

test('favorite feedback follows confirmed changes and cancels the previous timer', () => {
    const { context, nodes, timers } = setup();
    const change = context.window.handlers['favorite:changed'];
    change({ detail: {} });
    assert.equal(timers.size, 0);
    change({ detail: { liked: true } });
    assert.equal(nodes.acToast.dataset.kind, 'favorite');
    change({ detail: { liked: false } });
    assert.equal(timers.size, 1);
    assert.match(nodes.acToast.querySelector('span').textContent, /Removed/);
});

test('failed saves keep the playlist open for retry and only success produces a toast', async () => {
    const { context, nodes } = setup();
    const { document, window } = context;
    window.itPlayer = {};
    window.itCheckSessionExpired = () => false;
    document.getElementById('itTrackReport').href = 'https://example.test/settings/report';
    document.getElementById('itTrackDetails').href = 'https://example.test/track';
    document.getElementById('itPlaylistName').parentElement = element();
    const form = document.getElementById('itSaveTracks');
    form.dataset = { choices: '/choices', save: '/save' };
    let success = false;
    context.fetch = async (url, options) => {
        const ok = !options.method || success;
        return { ok, json: async () => ({ ok, data: [], message: ok ? 'Saved' : 'Try again' }) };
    };
    load('track-actions.js', context);
    await window.itTrackOptions({ id: 8, title: 'Paper Satellites' });
    assert.equal(nodes.itTrackReport.href, 'https://example.test/settings/report?trackId=8');
    const save = () => form.handlers.submit({ preventDefault() {} });
    await save();
    assert.equal(nodes.itTrackActions.open, true);
    assert.equal(nodes.itPlaylistFeedback.textContent, 'Try again');
    assert.equal(nodes.acToast.dataset.kind, undefined);
    assert.equal(form.querySelector('[type=submit]').disabled, false);
    success = true;
    await save();
    assert.equal(nodes.itTrackActions.open, false);
    assert.equal(nodes.acToast.dataset.kind, 'playlist');
    assert.equal(form.attributes['aria-busy'], undefined);
});

test('password visibility controls are independent and reset on pagehide', () => {
    const fields = ['Password', 'Confirm password'].map(label => ({
        id: label.replace(' ', ''), type: 'password', labels: [{ textContent: label }], before() {}
    }));
    const controls = [], pageHide = [];
    const document = {
        querySelectorAll: () => fields,
        createElement(tag) {
            const node = element();
            if (tag === 'button') controls.push(node);
            node.append = () => {};
            return node;
        }
    };
    load('after-class-entry.js', {
        document, window: { addEventListener(name, fn) { if (name === 'pagehide') pageHide.push(fn); } }
    });
    controls[0].handlers.click();
    assert.equal(fields[0].type, 'text');
    assert.equal(fields[1].type, 'password');
    assert.equal(controls[0].type, 'button');
    assert.equal(controls[1].attributes['aria-controls'], fields[1].id);
    for (const reset of pageHide) reset();
    assert.equal(fields[0].type, 'password');
    assert.equal(controls[0].attributes['aria-pressed'], 'false');
});

test('bulk transfer review identifies both accounts and cancellation leaves the form untouched', async () => {
    const { context, nodes } = setup();
    const form = element();
    form.isConnected = true;
    form.dataset = { review: 'Transfer?', transfer: 'yes', impact: 'No automatic undo.' };
    const names = { SourceUserId: 'Old account', DestinationUserId: 'New account' };
    form.elements = { namedItem: name => ({ selectedOptions: [{ textContent: names[name] }] }) };
    let submitted = 0;
    form.requestSubmit = () => submitted++;
    const event = { target: form, preventDefault() { this.defaultPrevented = true; } };
    context.document.submit(event);
    assert.equal(event.defaultPrevented, true);
    assert.equal(nodes.acConfirm.querySelector('p').textContent, 'Old account → New account. No automatic undo.');
    nodes.acConfirm.close('cancel');
    await Promise.resolve();
    assert.equal(submitted, 0);
});
