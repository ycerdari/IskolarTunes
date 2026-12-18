const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

const source = fs.readFileSync(path.join(__dirname, '../wwwroot/js/after-class-express.js'), 'utf8');
const home = fs.readFileSync(path.join(__dirname, '../Views/Home/Index.cshtml'), 'utf8');

// Exercise the real mount / disposal cycle without loading audio or a canvas.
function setup(localStorage, listener = 'one') {
    const window = new EventTarget();
    const document = new EventTarget();
    const options = Array.from(home.matchAll(/name="expressScene" value="([^"]+)"/g),
        match => ({ value: match[1], defaultChecked: match[1] === 'day', matches: () => true }));
    const picker = Object.assign(new EventTarget(), { hidden: true, querySelectorAll: () => options });
    const coach = { querySelectorAll: () => [], querySelector: () => null };
    const parts = {
        '#auScene': picker,
        '#auCoach': { content: { firstElementChild: { cloneNode: () => coach } } },
        '.au-stage': {}, '.au-horizon': { querySelector: () => null }
    };
    const root = {
        querySelector: name => parts[name], dataset: {}, classList: { add() {}, remove() {}, toggle() {} }
    };
    document.getElementById = id => id === 'iskoExpress' ? root : { dataset: { listener } };
    // A scene change must not send transport commands to the persistent player.
    window.itPlayer = {};
    vm.runInNewContext(source, { window, document, localStorage, matchMedia: () => new EventTarget() });
    const mount = () => window.dispatchEvent(new Event('it:init-page'));
    const dispose = () => window.dispatchEvent(new Event('it:before-swap'));
    function select(value) {
        const change = new Event('change');
        Object.defineProperty(change, 'target', { value: options.find(option => option.value === value) });
        picker.dispatchEvent(change);
    }
    mount();
    assert.equal(picker.hidden, false);
    return { data: root.dataset, mount, dispose, select };
}

test('Express defaults to daylight and restores only a known scene for that listener', () => {
    const saved = new Map([['it-express-scene:one', 'unknown']]);
    const storage = { getItem: k => saved.get(k), setItem: (k, v) => saved.set(k, v) };
    const ride = setup(storage);
    assert.equal(ride.data.scene, 'day');
    for (const scene of ['sunrise', 'day', 'sunset', 'night', 'midnight', 'rain']) {
        ride.select(scene);
        assert.equal(ride.data.scene, scene);
        assert.equal(setup(storage).data.scene, scene);
    }
    assert.equal(setup(storage, 'two').data.scene, 'day');
});

test('Express handles unavailable storage, partial navigation and rapid reversals', () => {
    const blocked = () => { throw new Error('Storage is unavailable'); };
    const ride = setup({ getItem: blocked, setItem: blocked });
    for (const scene of ['sunrise', 'night', 'day', 'midnight', 'rain', 'sunset']) {
        ride.select(scene);
        assert.equal(ride.data.scene, scene);
    }
    ride.dispose();
    ride.select('day');
    assert.equal(ride.data.scene, 'sunset');
    ride.mount();
    assert.equal(ride.data.scene, 'sunset');
    ride.select('night');
    assert.equal(ride.data.scene, 'night');
});
