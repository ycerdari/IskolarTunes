const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const source = fs.readFileSync(require('node:path').join(__dirname, '../wwwroot/js/database-recovery.js'), 'utf8');

function setup() {
    const calls = [], timers = [], banner = {hidden:true};
    const win = {
        document: {baseURI:'https://test.local/', getElementById: () => banner},
        location: {origin:'https://test.local'}, URL, DOMException, AbortController,
        setTimeout(fn) { timers.push(fn); return timers.length; },
        clearTimeout() {},
        async fetch(url, options) {
            calls.push({url, options});
            return win.response;
        }
    };
    win.window = win;
    win.response = new Response('', {status:503, headers:{'X-IskolarTunes-Recovery':'retry-read','Retry-After':'10'}});
    vm.runInNewContext(source, win);
    return {win,calls,timers,banner};
}
const flush = () => new Promise(resolve => setImmediate(resolve));

test('retry restores the exact GET and dismisses the banner', async () => {
    const {win,calls,timers,banner} = setup();
    const result = win.itRead('/search?q=two%20words#songs');
    await flush();
    assert.equal(banner.hidden,false);
    win.response = new Response('ok');
    timers.shift()();
    assert.equal((await result).status,200);
    assert.equal(calls.length,2);
    assert.equal(calls[0].url,calls[1].url);
    assert.equal(banner.hidden,true);
});
test('POST, remote requests and unmarked errors never repeat', async () => {
    const {win,calls,timers} = setup();
    await win.itRead('/library',{method:'POST',body:'save'});
    await win.itRead('https://external.example/');
    win.response = new Response('',{status:503});
    await win.itRead('/notifications/count');
    assert.equal(calls.length,3);
    assert.equal(timers.length,0);
});
test('aborting a stale search stops its retries', async () => {
    const {win,calls,banner} = setup();
    const abort = new AbortController();
    const result = win.itRead('/search?q=old',{signal:abort.signal});
    await flush();
    abort.abort();
    await assert.rejects(result,{name:'AbortError'});
    assert.equal(calls.length,1);
    assert.equal(banner.hidden,true);
});
test('persistent outages are bounded and leave a manual fallback', async () => {
    const {win,calls,timers,banner} = setup();
    const result = win.itRead('/library');
    for(let i=0;i<8;i++){await flush();timers.shift()();}
    assert.equal((await result).status,503);
    assert.equal(calls.length,9);
    assert.equal(banner.hidden,true);
});
