const test = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const vm = require('node:vm');
const read = path => readFileSync(join(__dirname, '..', path), 'utf8');
const nav = read('Views/Shared/_FeatureNavigation.cshtml');
const entries = [...nav.matchAll(/\("([^"]+)", "([^"]+)", "(\w+)", (\d+), "([^"]+)"\)/g)];

test('all twelve original destinations have unique numbers, task descriptions and artwork', () => {
    assert.deepEqual(entries.map(x => +x[4]).sort((a,b) => a-b), Array.from({length: 12}, (_,i) => i+1));
    const art = read('Views/Shared/_UniverseArt.cshtml');
    for (const [, , , controller, number] of entries) {
        const page = read('Views/' + controller + '/Index.cshtml');
        assert.ok(page.includes('name="_UniverseArt" model="' + number + '"'), controller);
        assert.ok(page.includes('name="_UniverseTrail"'));
        assert.ok(art.includes('case ' + number + ':'));
        assert.equal(page.match(/<h1\b/g).length, 1);
    }
});

function target(data = {}) {
    const events = new Map();
    return Object.assign({
        addEventListener(key, fn) { if (!events.has(key)) events.set(key,new Set()); events.get(key).add(fn); },
        removeEventListener(key, fn) { events.get(key)?.delete(fn); },
        emit(key, event) { for (const fn of [...(events.get(key) || [])]) fn(event); },
        get size() { return [...events.values()].reduce((n,s) => n + s.size,0); }
    }, data);
}

test('changing Explore order moves the same links, supports blocked storage and preserves tab order', () => {
    const lists = Array.from(new Set(entries.map(x => x[1])), group => ({
        children: entries.filter(x => x[1] === group).map(x => ({ dataset: {stop:x[4]} })),
        replaceChildren(...items) { this.children = items; }
    }));
    const original = lists.flatMap(list => list.children);
    const groups = { querySelectorAll: () => lists };
    const numbers = { parentElement: {}, replaceChildren(...items) { this.children = items; } };
    const controls = ['group','number'].map(order => ({
        dataset: {order}, closest() { return this; }, setAttribute(_,v) { this.pressed = v; }
    }));
    const order = target({querySelectorAll: () => controls});
    const drawer = target({querySelectorAll: () => [], querySelector: selector =>
        ({'.au-order':order, '[data-categories]':groups, '[data-numbers]':numbers})[selector]});
    const document = target({documentElement:{style:{setProperty(){}}},querySelector:key => key === '.it-header-persistent' ? {} : null,
        getElementById:id => ({itFeatureDrawer:drawer,itFeaturesToggle:target()})[id]});
    const blocked = () => { throw Error('disabled'); };
    vm.runInNewContext(read('wwwroot/js/feature-navigation.js'), {
        window:target(), document, URL, location:{href:'https://example.test/'},
        localStorage:{getItem:blocked,setItem:blocked}
    });
    order.emit('click',{target:controls[1]});
    assert.equal(groups.hidden, true);
    assert.equal(controls[1].pressed, 'true');
    assert.deepEqual(numbers.children.map(item => +item.dataset.stop), Array.from({length:12},(_,i) => i+1));
    assert.ok(numbers.children.every(item => original.includes(item)));
    order.emit('click',{target:controls[0]});
    assert.equal(numbers.hidden, true);
    assert.deepEqual(lists.flatMap(list => list.children), original);
});

test('Isko Express stops scenic motion on buffering, hidden tabs, reduced motion and swaps', () => {
    let callback, observed, seconds = 3, flow = 'playing';
    const layer = {style:{}}, wheel = {style:{}};
    const coach = {querySelectorAll:() => [wheel],querySelector:() => ({style:{}})};
    const choices = ['day', 'rain'].map(value => ({ value, matches: () => true }));
    const picker = target({ querySelectorAll: () => choices });
    const holder = {append(){},offsetWidth:104,parentElement:{style:{width:'20%'},parentElement:{offsetWidth:600}}};
    const nodes = { '#auCoach':{content:{firstElementChild:{cloneNode:() => coach}}}, '#auScene':picker,
        '.au-stage':{}, '.au-horizon':{querySelector:() => layer}, '.it-jeep':holder };
    const root = {dataset:{}, classList:{toggle(){}, add(){}, remove(){}},querySelector:key => nodes[key]};
    const document = target({getElementById:() => root,documentElement:{hasAttribute:() => false}});
    const media = target({matches:false});
    const window = target({itPlayer:{getPlaybackFlow:() => flow,
        getPlaybackPosition:() => ({duration:120,seconds,trackId:1})}});
    window.IntersectionObserver = class { constructor(fn){observed=fn;} observe(){} disconnect(){} };
    const app = {window,document,matchMedia:()=>media,IntersectionObserver:window.IntersectionObserver,
        requestAnimationFrame(fn){callback=fn;return 1;}, cancelAnimationFrame(){callback=null;}};
    vm.runInNewContext(read('wwwroot/js/after-class-express.js'), app);
    window.emit('it:init-page');
    assert.ok(!callback);
    observed([{isIntersecting:true}]);
    callback();
    seconds += .1;
    callback();
    const firstSpin = wheel.style.transform;
    assert.match(firstSpin,/^rotate\(/);
    assert.match(layer.style.transform,/^translate3d/);
    seconds = 72;
    callback();
    assert.equal(wheel.style.transform,firstSpin);
    picker.emit('change', {target: choices[1]});
    assert.equal(root.dataset.scene,'rain');
    flow='waiting';
    window.emit('player:flow');
    assert.ok(!callback);
    flow='playing';
    window.emit('player:flow');
    assert.ok(callback);
    document.hidden=true;
    document.emit('visibilitychange');
    assert.ok(!callback);
    document.hidden=false;
    document.emit('visibilitychange');
    media.matches=true;
    media.emit('change');
    assert.ok(!callback);
    media.matches=false;
    media.emit('change');
    observed([{isIntersecting:false}]);
    assert.ok(!callback);
    observed([{isIntersecting:true}]);
    window.emit('it:before-swap');
    assert.ok(!callback);
    assert.equal(media.size + document.size + picker.size,0);
    assert.equal(window.size,2);
    window.emit('it:init-page');
    assert.equal(root.dataset.scene, 'rain');
    assert.equal(choices[1].checked, true);
});
