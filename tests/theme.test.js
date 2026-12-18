const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const script = fs.readFileSync('wwwroot/js/theme-init.js', 'utf8');

function page(saved, blocked = false, defaultTheme) {
    const window = new EventTarget();
    const button = new EventTarget();
    button.setAttribute = (key, value) => { button[key] = value; };
    const root = { dataset: { defaultTheme } };
    const document = Object.assign(new EventTarget(), {
        readyState: 'loading', documentElement: root,
        getElementById: id => id === 'themeToggle' ? button : null
    });
    const localStorage = {
        getItem(key) {
            assert.equal(key, 'it-theme');
            if (blocked) throw Error('Storage denied');
            return saved;
        },
        setItem(key, value) {
            assert.equal(key, 'it-theme');
            if (blocked) throw Error('Storage denied');
            saved = value;
        }
    };
    const run = () => vm.runInNewContext(script, { window, document, localStorage, Event });
    run();
    return { window, button, root, document, localStorage, run };
}

test('restores before controls load and binds only once, even after repeated initialization', () => {
    const { window, button, root, document, run } = page('light');
    assert.equal(root.dataset.bsTheme, 'light');
    run();
    document.dispatchEvent(new Event('DOMContentLoaded'));
    assert.equal(button['aria-label'], 'Switch to dark mode');
    let changes = 0;
    window.addEventListener('it:theme-changed', () => changes++);
    for (let i = 0; i < 100; i++) {
        assert.equal(button.dispatchEvent(new Event('click', { cancelable: true })), false);
        assert.equal(root.dataset.bsTheme, i % 2 ? 'light' : 'dark');
        assert.equal(window.itTheme.read(), root.dataset.bsTheme);
        assert.equal(button.title, i % 2 ? 'Switch to dark mode' : 'Switch to light mode');
    }
    assert.equal(changes, 100);
});

test('blocked storage and invalid values still allow in-page switching', () => {
    for (const blocked of [true, false]) {
        const { window, document, button, root } = page('unknown', blocked);
        document.dispatchEvent(new Event('DOMContentLoaded'));
        assert.equal(root.dataset.bsTheme, 'dark');
        button.dispatchEvent(new Event('click'));
        window.itTheme.set('unknown');
        assert.equal(root.dataset.bsTheme, 'light');
    }
});

test('settings, other tabs and restored pages update the label without echoing writes', () => {
    const { window, document, button, root, localStorage } = page('dark');
    document.dispatchEvent(new Event('DOMContentLoaded'));
    window.itTheme.set('light');
    assert.equal(button.title, 'Switch to dark mode');
    localStorage.setItem('it-theme', 'dark');
    localStorage.setItem = () => assert.fail('unexpected storage write');
    window.dispatchEvent(Object.assign(new Event('storage'), { key: 'it-theme' }));
    assert.equal(button.title, 'Switch to light mode');
    localStorage.getItem = () => 'light';
    window.dispatchEvent(Object.assign(new Event('pageshow'), { persisted: true }));
    assert.equal(root.dataset.bsTheme, 'light');
});

test('guest theme defaults to cream and preserves an explicit dark choice', () => {
    assert.equal(page(null, false, 'light').root.dataset.bsTheme, 'light');
    assert.equal(page(null, true, 'light').root.dataset.bsTheme, 'light');
    assert.equal(page('dark', false, 'light').root.dataset.bsTheme, 'dark');
    assert.equal(page(null).root.dataset.bsTheme, 'dark');
});
