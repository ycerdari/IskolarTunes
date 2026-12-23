const test = require('node:test');
const assert = require('node:assert/strict');
const design = import('../wwwroot/secret-sessions/design.js');
const storage = import('../wwwroot/secret-sessions/shelf.js');

test('every pressing, deck and room can be shared without leaking a private design', async () => {
    const {blank, vinyl, decks, rooms, sticker, unwrap} = await design;
    assert.deepEqual([vinyl.length, decks.length, rooms.length], [20,5,16]);
    const codes = new Set();
    for (const disc of vinyl.keys()) for (const deck of decks.keys()) for (const room of rooms.keys()) {
        const d = {...blank(), disc, deck, room, a:'#004fba', b:'#defffc', art:'private',
            trackIds:[2,4], title:'My title', note:'Secret', collection:'Private'};
        const code = sticker(d);
        assert.match(code, /^v1[01][0-9][0-4][0-9a-f]{13}$/);
        codes.add(code);
        const restored = unwrap({sticker:code, trackId:42, title:'Shared'});
        assert.deepEqual([restored.disc,restored.deck,restored.room,restored.a,restored.b],
            [disc,deck,room,d.a,d.b]);
        assert.deepEqual([restored.title,restored.note,restored.art,restored.collection,restored.trackIds],
            ['Shared','','','',[42]]);
    }
    assert.equal(codes.size,1600);
});

test('stored drafts only restore bounded values and embedded JPEG artwork', async () => {
    const {blank, clean} = await design;
    assert.deepEqual(clean(null),blank());
    const d = clean({title:'x'.repeat(200),disc:20,room:-1,deck:3.4,art:'https://example.org/pixel',
        trackIds:[-1,0,1.2,4,'5'], a:'red', b:'#123456', favorite:'1',extra:'unknown'});
    assert.equal(d.title.length,48);
    assert.deepEqual([d.disc,d.room,d.deck,d.art,d.trackIds,d.a,d.b,d.favorite,d.extra],
        [19,0,blank().deck,'',[4],blank().a,'#123456',false,undefined]);
    assert.equal(clean({art:'data:image/svg+xml;base64,AAAA'}).art,'');
    assert.equal(clean({art:'data:image/jpeg;base64,AAAA'}).art,'data:image/jpeg;base64,AAAA');
    assert.equal(clean({trackIds:Array(220).fill(3)}).trackIds.length,200);
});

test('tonearm tip stays on the requested groove through the whole track', async () => {
    const {needleAngle,seekFraction} = await design;
    for(let f=0;f<=1;f+=.01) {
        const a=needleAngle(f);
        const groove=seekFraction(946-621*Math.sin(a),126+621*Math.cos(a));
        assert.ok(Math.abs(groove-f)<1e-8);
    }
    assert.equal(seekFraction(406,390),1);
    assert.equal(seekFraction(0,0),0);
});

test('shelf rejects stale saves until reloaded and sends the CSRF token', async t => {
    const {Shelf} = await storage;
    const shelf = new Shelf('/shelf',{querySelector:()=>({value:'token'})});
    global.window = {};
    t.after(()=>delete global.window);
    const requests = [];
    t.mock.method(global,'fetch',async (url,options)=>{
        requests.push(options);
        if (requests.length===2) return new Response('',{status:409});
        return Response.json({records:[], revision:'r'+requests.length});
    });
    await assert.rejects(shelf.run([]),/Reload/);
    await shelf.run();
    await assert.rejects(shelf.run([{title:'Late save'}]),/Another tab/);
    assert.equal(requests[1].headers.RequestVerificationToken,'token');
    assert.equal(JSON.parse(requests[1].body).revision,'r1');
    assert.equal(shelf.loaded,false);
    assert.deepEqual(shelf.records,[]);
    await assert.rejects(shelf.run([]),/Reload/);
    await shelf.run();
    await assert.rejects(shelf.run(Array(25).fill({})),/24 maximum/);
    await shelf.run([]);
    assert.equal(JSON.parse(requests[3].body).revision,'r3');
    assert.equal(shelf.busy,false);
    assert.equal(shelf.revision,'r4');
});
