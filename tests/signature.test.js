const test = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const vm = require('node:vm');
const read = file => readFileSync(join(__dirname,'..',file),'utf8');

function setup() {
    const events={}, controls={}, messages=[];
    const player = {
        getPlaybackPosition:()=>({trackId:9,seconds:30,duration:150}),
        getCurrentTrack:()=>({id:9,title:'Regular song',artist:'Regular artist'}),
        isPlaying:()=>false, isPrivate:()=>false, source:()=>'', yieldPlayback() {}, next(){ this.changed=true; }
    };
    const document = {
        getElementById:()=>({getAttribute:()=>'/art/'}),
        addEventListener(name,fn){events[name]=fn;}
    };
    const mediaSession={setActionHandler(name,fn){controls[name]=fn;},setPositionState(value){this.position=value;}};
    const window = {itPlayer:player,MediaMetadata:true,addEventListener(name,fn){events[name]=fn;}};
    let channel;
    const options = {
        document,window,navigator:{mediaSession},
        MediaMetadata:class { constructor(obj){Object.assign(this,obj);} },
        BroadcastChannel:class {constructor(){channel=this;} postMessage(message){messages.push(message);}}
    };
    vm.runInNewContext(read('wwwroot/js/media-session.js'),options);
    const blind = {id:'itUnheardAudio',currentTime:6,duration:21,paused:false,
        pause(){this.paused=true;events.pause({target:this});},
        play(){this.paused=false;return Promise.resolve();}};
    return {mediaSession,events,controls,channel,messages,blind};
}

test('device controls target the mystery song until exit without publishing artist or cover', () => {
    const {mediaSession,events,controls,messages,blind} = setup();
    assert.equal(mediaSession.metadata.artist,'Regular artist');
    events.play({target:blind});
    events['player:changed']();
    assert.equal(mediaSession.metadata.title,'Unheard');
    assert.equal(mediaSession.metadata.artist,'IskolarTunes');
    assert.equal(mediaSession.metadata.artwork,undefined);
    controls.seekforward({seekOffset:100});
    assert.equal(blind.currentTime,21);
    controls.pause();
    assert.equal(blind.paused,true);
    assert.deepEqual(messages,['playing']);
    events['it:before-swap']();
    assert.equal(mediaSession.metadata.artist,'Regular artist');
});

test('a competing tab interrupts blind playback and regular playback restores its session', () => {
    const {mediaSession,events,channel,blind} = setup();
    events.play({target:blind});
    channel.onmessage({data:'playing'});
    assert.equal(blind.paused,true);
    assert.equal(mediaSession.playbackState,'paused');
    events['player:audible']();
    assert.equal(mediaSession.metadata.title,'Regular song');
});

test('compact Queue remains reachable and both fullscreen modes share one transport', () => {
    const dock = read('Views/Shared/_Layout.cshtml');
    const full = read('Views/Shared/_NowPlaying.cshtml');
    assert.match(dock,/it-dock-text" data-expand-player/);
    assert.match(dock,/data-action="show-panel"[^>]*data-panel-tab="queue"/);
    assert.equal(full.match(/data-room-choice=/g).length,2);
    assert.equal(full.match(/class="it-transport"/g).length,1);
    const css=read('wwwroot/css/after-class-signature.css');
    for (const size of ['compact','narrow','tiny']) assert.ok(css.includes('.hf-'+size+' [data-panel-tab=queue]'));
});

test('artist applications keep validation and use local redirects while the song plays', () => {
    for(const name of ['Collaborations','IskoSessions']) {
        const controller=read('Controllers/'+name+'Controller.cs');
        assert.match(controller,/MusicNavigation/);
        assert.match(controller,/AutoValidateAntiforgeryToken/);
        const page=read('Views/'+name+'/Index.cshtml');
        for(const action of ['Apply','Withdraw']) {
            assert.ok(page.match(/<form\b[^>]+>/g).some(tag=>tag.includes('asp-action="'+action+'"') && tag.includes('data-nav')));
        }
    }
});
