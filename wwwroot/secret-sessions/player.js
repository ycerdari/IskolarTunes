import { clamp, needleAngle, seekFraction } from './design.js';

const paths={
    previous:'M5 5v14M19 5 8 12l11 7Z',next:'M19 5v14M5 5l11 7-11 7Z',
    play:'M6 4l13 8-13 8Z',pause:'M6 5h3v14H6zM15 5h3v14h-3z',
    sound:'M3 9v6h4l5 4V5L7 9ZM16 8q4 4 0 8M19 5q7 7 0 14',
    muted:'M3 9v6h4l5 4V5L7 9ZM16 9l6 6m0-6-6 6',
    close:'M5 5l14 14M5 19 19 5',list:'M3 5h18M3 12h18M3 19h12',
    repeat:'M16 2l4 4-4 4M20 6H7Q3 6 3 11M8 22l-4-4 4-4M4 18h13q4 0 4-5',
    shuffle:'M3 6h3c5 0 6 12 11 12h4m-3-3 3 3-3 3M3 18h3q2 0 4-4m4-5q2-3 4-3h3m-3-3 3 3-3 3',
    focus:'M3 9V3h6M15 3h6v6M3 15v6h6m6 0h6v-6',
    light:'M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1 1m12 12 1 1M5 19l1-1M18 6l1-1M17 12a5 5 0 1 0-10 0 5 5 0 1 0 10 0',
    mix:'M3 7h4m4 0h10M3 17h10m4 0h4M7 5h4v4H7zm6 10h4v4h-4z'
};
export const icon = name => `<svg aria-hidden="true" viewBox="0 0 24 24"><path d="${paths[name]}"/></svg>`;
export const button = (id,name,label) =>
    `<button id="${id}" aria-label="${label}" title="${label}">${icon(name)}</button>`;
const clock = t => Math.floor(t/60)+':'+String(Math.floor(t%60)).padStart(2,'0');

export const transport = `<footer>
    <div class="song" aria-live="polite"><div id="title"></div><div id="artist"></div></div>
    <div class="transportArea">
        <div class="transport">
            ${button('shuffle','shuffle','Shuffle')}${button('prev','previous','Previous song')}
            ${button('play','play','Play')}${button('next','next','Next song')}${button('repeat','repeat','Repeat')}
        </div>
        <div class="line"><span id="time"></span><input id="seek" aria-label="Seek" type="range" step=".1" min="0"><span id="duration"></span></div>
    </div>
    <div class="row right">
        ${button('mute','sound','Mute')}<input type="range" min="0" max="100" id="volume" aria-label="Music volume">
        ${button('queue','list','Queue')}${button('mix','mix','Sound and timer')}${button('focus','focus','Focus mode')}
    </div>
</footer>`;

export function connect(root,player,signal,changed) {
    const $=id=>root.getElementById(id);
    const seek=$('seek'),arm=$('arm'),disc=$('disc'),knob=$('knob');
    let preview=null, dragging=false;
    function angle(rad) {
        arm.dataset.angle=rad;
        arm.style.transform='rotate('+rad+'rad)';
    }
    function position() {
        const {seconds,duration}=player.getPlaybackPosition();
        const t=preview??seconds;
        seek.disabled=!duration;
        seek.max=duration||1;
        seek.value=t;
        $('time').textContent=clock(t);
        $('duration').textContent=clock(duration||0);
        if(!dragging) angle(player.isPlaying()||preview!==null ? needleAngle(duration?t/duration:0) : -.06);
    }
    function sound() {
        const {volume,muted}=player.getControls();
        $('volume').value=Math.round(volume*100);
        if($('gain')) $('gain').value=$('volume').value;
        knob.style.transform='rotate('+(volume*270-135)+'deg)';
        knob.setAttribute('aria-valuenow',$('volume').value);
        $('mute').innerHTML=icon(muted?'muted':'sound');
        $('mute').ariaLabel=$('mute').title=muted?'Unmute':'Mute';
        if($('silence')) $('silence').textContent=$('mute').title;
    }
    function sync() {
        const track=player.getCurrentTrack(),playing=player.isPlaying();
        const state=player.getState();
        $('title').textContent=track?.title||'No track selected';
        $('artist').textContent=track?.artist||'Choose a song in IskolarTunes';
        for (const id of ['motor','play']) {
            $(id).innerHTML=icon(playing?'pause':'play');
            $(id).ariaLabel=$(id).title=playing?'Pause':'Play';
        }
        for (const id of ['prev','next','play','motor','shuffle','repeat']) $(id).disabled=!track;
        $('shuffle').setAttribute('aria-pressed',String(state.shuffle));
        $('repeat').setAttribute('aria-pressed',String(state.repeat!=='0'));
        $('repeat').ariaLabel=$('repeat').title='Repeat '+['off','all','one'][state.repeat];
        $('repeat').innerHTML=icon('repeat')+(state.repeat==='2'?'1':'');
        sound();position();changed();
    }
    for (const [id,action] of Object.entries({play:'togglePlay',motor:'togglePlay',prev:'previous',
        next:'next',mute:'toggleMute',repeat:'toggleRepeat',shuffle:'toggleShuffle'}))
        $(id).onclick=()=>{player[action]();sound();};
    $('play').className='primary';
    function volume(n) {
        if(player.getControls().muted) player.toggleMute();
        player.setVolume(n);sound();
    }
    $('volume').oninput=e=>volume(+e.target.value/100);
    knob.onkeydown=e=>{
        if(['ArrowUp','ArrowRight','ArrowLeft','ArrowDown'].includes(e.key)) {
            e.preventDefault();
            volume(player.getControls().volume+(['ArrowUp','ArrowRight'].includes(e.key)?.05:-.05));
        }
    };
    seek.oninput=()=>{preview=+seek.value;position();};
    seek.onchange=()=>{preview=null;player.seekTo(+seek.value);position();};
    seek.onpointercancel=()=>{preview=null;position();};

    function gesture(node,start,move,end) {
        node.onpointerdown=e=>{
            if(!e.isPrimary||e.button!==0) return;
            e.preventDefault();node.setPointerCapture(e.pointerId);
            if (node===knob) knob.focus({preventScroll:true});
            const initial=start(e);
            node.onpointermove=p=>{if(p.pointerId===e.pointerId)move(p,initial);};
            node.onlostpointercapture=()=>{
                node.onpointermove=null;
                end(initial);
            };
            node.onpointercancel=()=>{initial.cancel=true;};
        };
    }
    gesture(knob,e=>({y:e.clientY,v:player.getControls().volume}),(e,p)=>volume(p.v+(p.y-e.clientY)/150),()=>{});
    const point=e=>{
        const rect=$('plinth').getBoundingClientRect();
        return [(e.clientX-rect.x)*1100/rect.width,(e.clientY-rect.y)*780/rect.height];
    };
    const radians=([x,y])=>Math.atan2(y-390,x-406);
    gesture(disc,e=>({angle:radians(point(e)),...player.getPlaybackPosition()}),(e,p)=>{
        const a=radians(point(e)),diff=a-p.angle;
        p.angle=a;
        preview=clamp((preview??p.seconds)+Math.atan2(Math.sin(diff),Math.cos(diff))*5,0,p.duration);
        position();
    },p=>{
        if (!p.cancel && preview!==null && p.trackId===player.getPlaybackPosition().trackId) player.seekTo(preview);
        preview=null;position();
    });
    gesture(arm,e=>{
        dragging=true;arm.classList.add('drag');
        return {x:e.clientX,y:e.clientY,...player.getPlaybackPosition()};
    },(e,p)=>{
        if(Math.hypot(e.clientX-p.x,e.clientY-p.y)<5) return;
        const [x,y]=point(e);
        p.lift=x>805;
        p.moved=true;
        const f=seekFraction(x,y);
        angle(p.lift?-.06:needleAngle(f));
        preview=p.duration*f;position();
    },p=>{
        dragging=false;arm.classList.remove('drag');
        if(!p.cancel && p.trackId===player.getPlaybackPosition().trackId) {
            if(!p.moved) player.togglePlay();
            else if(p.lift) player.pause();
            else {player.seekTo(preview);player.play();}
        }
        preview=null;position();
    });
    window.addEventListener('player:progress',position,{signal});
    window.addEventListener('player:changed',sync,{signal});
    sync();
    return {volume,sound};
}
