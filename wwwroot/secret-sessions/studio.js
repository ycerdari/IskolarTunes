import { blank, clean, unwrap, sticker, vinyl, rooms, decks, pickDisc, pickDeck, suggest, limits, lengths } from './design.js';
import { surface, renderDeck, renderArm, renderDisc, renderSleeve } from './art.js';
import { animate, scenery, snapshot, Ambience } from './atmosphere.js';
import { Shelf, memory, upload, download, readImage } from './shelf.js';
import { connect, button, icon, transport } from './player.js';

const shell=`<dialog aria-label="Secret Sessions">
    <canvas id="scenery" width="1200" height="800"></canvas>
    <canvas id="particles" width="1200" height="800"></canvas><div class="shade"></div>
    <header>
        <div class="brand"><small>IskolarTunes</small>Secret Sessions</div>
        <nav aria-label="Session tools">
            <button id="room">Listen</button><button id="edit">Atelier</button>
            <button id="shelf">Shelf</button><button id="save">Save</button>
        </nav>
        <button id="exit">Exit ${icon('close')}</button>
    </header>
    <main>
        <div class="stage">
            <div class="setup">
                <button class="sleeve" id="flip" aria-label="Flip record sleeve" title="Flip sleeve">
                    <canvas id="sleeve" width="800" height="800"></canvas>
                </button>
                <div class="deck">
                    <canvas id="plinth" width="1100" height="780"></canvas>
                    <canvas id="disc" width="900" height="900" title="Drag the record to seek"></canvas>
                    <div id="spindle"></div>
                    <canvas id="arm" width="160" height="770" title="Tap to play or pause. Drag to a groove to seek."></canvas>
                    <span id="led"></span>${button('motor','play','Play')}
                    <button id="knob" role="slider" aria-label="Turntable volume" aria-valuemin="0"
                        aria-valuemax="100" title="Drag vertically to adjust volume"></button>
                </div>
            </div>
            <button id="scene">${icon('light')}<span></span> ▾</button>
        </div>
        <aside hidden aria-label="Session controls"><section></section></aside>
    </main>
    ${transport}
    <button id="restore" hidden>Show controls</button>
    <div class="notice" role="status"></div>
</dialog>`;

const tabs=['Disc','Label','Art','Deck','Room','Export'];
const urlFor=file=>new URL(file,import.meta.url).href;
let atlasPromise;

export async function enter({ key, gift, first, url, onSticker }) {
    if (document.querySelector('it-secret-session')) return;
    const host=document.createElement('it-secret-session');
    const root=host.attachShadow({mode:'open'});
    root.innerHTML=shell;
    const css=document.createElement('link');
    css.rel='stylesheet';css.href=urlFor('room.css');
    const loaded=new Promise((resolve,reject)=>{css.onload=resolve;css.onerror=reject;});
    root.append(css);
    document.body.append(host);
    const $=id=>root.getElementById(id);
    const dialog=root.querySelector('dialog'),aside=root.querySelector('aside'),panel=root.querySelector('section');
    const player=window.itPlayer, shelf=new Shelf(url,document.getElementById('itPersistentPlayer'));
    const lifetime=new AbortController(), signal=lifetime.signal;
    const store=memory(key), ambience=new Ambience();
    const undo=[],redo=[];
    let d=gift?unwrap(gift):player.isPrivate()?blank():store.load(), selected=null,back=false,mode='',tab='Disc',filter='';
    let photo,cover,atlas,coverUrl,photoUrl,animation,bridge,noticeTimer,draftTimer,historyKey;
    let changedDraft=false, lastSong, historyTime=0, hardware, repaint;
    let loading;

    function say(message) {
        root.querySelector('.notice').textContent=message;
        clearTimeout(noticeTimer);
        noticeTimer=setTimeout(()=>root.querySelector('.notice').textContent='',4500);
    }
    const guard=action=>async event=>{
        try { await action(event); }
        catch(error) {
            if(!shelf.loaded && !shelf.busy) {
                selected=null;
                if(mode==='shelf') show('shelf');
            }
            say(error.message || 'Please try again.');
        }
    };
    function remember() {
        clearTimeout(draftTimer);
        if (changedDraft && !player.isPrivate() && !store.save(d)) say('Browser storage full. Save to your account before exiting.');
    }
    function dispose() {
        if(signal.aborted) return;
        remember();clearTimeout(noticeTimer);
        lifetime.abort(); cancelAnimationFrame(repaint); animation?.stop();ambience.dispose();
        if(document.fullscreenElement===host) document.exitFullscreen().catch(()=>{});
        host.remove();
    }
    function title() { return d.title.trim() || player.getCurrentTrack()?.title || 'Side A'; }
    function by() { return d.by.trim() || player.getCurrentTrack()?.artist || 'IskolarTunes'; }
    function audio() {
        try { ambience.set(d,player.isPlaying() && !player.getControls().muted); }
        catch { say('Ambient sound is unavailable in this browser.'); }
    }
    function covers() {
        const track=player.getCurrentTrack();
        const src=track?.hasCover ? document.getElementById('itPersistentPlayer').dataset.coverUrl+track.id : '';
        if(coverUrl!==src) {
            coverUrl=src;cover=null;
            if(src) readImage(src).then(img=>{if(coverUrl===src) {cover=img;paint();}}).catch(()=>{});
        }
        const data=d.art;
        if(photoUrl!==data) {
            photoUrl=data;photo=null;
            if(data) readImage(data).then(img=>{if(data===photoUrl) {photo=img;paint();}})
                .catch(()=>say('The photo could not be opened.'));
        }
    }
    function paint() {
        if (signal.aborted) return;
        covers();
        scenery($('scenery'),d,atlas,photo);
        renderSleeve($('sleeve'),d,title(),by(),photo || cover,atlas,back);
        $('flip').classList.toggle('revealed',back);
        renderDisc($('disc'),d,title(),by(),photo || cover);
        $('disc').style.opacity=d.opacity/100;
        const finish=[d.deck,d.metal,d.body,d.lamp].join();
        if(hardware!==finish) {
            renderDeck($('plinth'),d);
            renderArm($('arm'),d);
            hardware=finish;
        }
        $('scene').querySelector('span').textContent=rooms[d.room];
        audio();
    }
    function changed() {
        const track=player.getCurrentTrack();
        const stamp=[track?.id,track?.title,track?.artist,track?.hasCover].join();
        if(stamp!==lastSong) {lastSong=stamp;paint();}
        audio();
        if(mode==='queue') show('queue');
    }

    // Group a continuous slider or typing gesture into one undo step.
    function update(diff,key=null) {
        if (!key || key!==historyKey || Date.now()-historyTime>800) {
            undo.push(d);if(undo.length>35) undo.shift();
        }
        historyKey=key;historyTime=Date.now();redo.length=0;
        d={...d,...diff};
        dirty();
    }
    function dirty() {
        changedDraft=true;
        clearTimeout(draftTimer);draftTimer=setTimeout(remember,350);
        if($('undo')) $('undo').disabled=!undo.length;
        if($('redo')) $('redo').disabled=!redo.length;
        cancelAnimationFrame(repaint);
        repaint=requestAnimationFrame(paint);
    }
    function travel(from,to) {
        if(!from.length) return;
        historyKey=null;to.push(d);d=from.pop();dirty();show('edit');
    }
    function focus(on) {
        dialog.classList.toggle('focus',on);
        $('restore').hidden=!on;
        $('scene').hidden=on;
        if(on) {show('');$('restore').focus();}
        else $('focus').focus();
    }
    function show(next,tool=tab) {
        mode=next;tab=tool;
        aside.hidden=!next;panel.replaceChildren();aside.scrollTop=0;
        for (const id of ['room','edit','shelf','queue','mix'])
            $(id).setAttribute('aria-pressed',String((next||'room')===id));
        if(!next) return;
        const heading=element(panel,'div','heading row');
        element(heading,'h2','',({edit:'Vinyl Atelier',mix:'Sound & timer',queue:'Play queue',shelf:'Record Shelf'})[next]);
        const close=action(heading,'Close panel',()=>{show('');$('room').focus();});
        close.ariaLabel='Close panel';close.innerHTML=icon('close');
        if(next==='edit') editor();
        if(next==='shelf') collection();
        if(next==='queue') queue();
        if(next==='mix') mixer();
    }
    function element(parent,tag,cls='',content='') {
        const el=document.createElement(tag);
        el.className=cls;el.textContent=content;parent.append(el);
        return el;
    }
    function action(parent,label,fn,cls='') {
        const el=element(parent,'button',cls,label);
        el.onclick=guard(fn);
        return el;
    }
    const paragraph=s=>element(panel,'p','',s);
    const tools=()=>element(panel,'div','row tools');
    function field(key,label,kind='range',options=null) {
        const row=element(panel,'label',['range','color','checkbox'].includes(kind)?'':'field',label);
        if(kind==='range') element(row,'output','',d[key]);
        const input=element(row,kind==='select'?'select':kind==='textarea'?'textarea':'input');
        if(kind==='select') options.forEach((name,i)=>input.add(new Option(name,i)));
        else if(kind!=='textarea') input.type=kind;
        if(kind==='range') [input.min,input.max]=limits[key]||[0,100];
        if(key in lengths) input.maxLength=lengths[key];
        if(kind==='checkbox') input.checked=d[key];else input.value=d[key];
        input.setAttribute('aria-label',label);
        input.oninput=()=>{
            const value=kind==='checkbox'?input.checked:['range','select'].includes(kind)?+input.value:input.value;
            if(kind==='range') row.querySelector('output').value=value;
            update({[key]:value},key);
            if(key==='effect' && value) animation.react();
            if(key==='note' && !back) {back=true;paint();}
        };
        return input;
    }
    function gallery(key,items,apply,preview) {
        const grid=element(panel,'div','grid '+(key==='disc'?'discs':''));
        items.forEach((item,i)=>{
            const name=Array.isArray(item)?item[0]:item;
            const el=action(grid,name,()=>{
                update(apply(i));
                for(const other of grid.children) other.setAttribute('aria-pressed',String(other===el));
                showPreservingScroll(el);
            });
            el.ariaLabel=name;
            el.setAttribute('aria-pressed',String(i===d[key]));
            el.prepend(preview(i));
        });
    }
    function showPreservingScroll(el) {
        const top=aside.scrollTop;
        const name=el.ariaLabel;
        show('edit');
        aside.scrollTop=top;
        [...panel.querySelectorAll('button')].find(b=>b.ariaLabel===name)?.focus({preventScroll:true});
    }

    // Reuse thumbnails across edits rather than repainting all 20 discs on each keystroke.
    const thumbs=new Map();
    function thumbnail(kind,i) {
        const cacheKey=kind+i;
        if (!thumbs.has(cacheKey)) {
            const small=surface(kind==='disc'?154:260,kind==='disc'?154:184);
            const source=surface(kind==='disc'?900:1100,kind==='disc'?900:780);
            const settings={...blank(),...pickDisc(i),...pickDeck(kind==='disc'?0:i)};
            if(kind==='disc') renderDisc(source,settings,'SS','');
            else renderDeck(source,settings);
            small.getContext('2d').drawImage(source,0,0,small.width,small.height);
            thumbs.set(cacheKey,small);
        }
        return thumbs.get(cacheKey);
    }
    function editor() {
        const modes=element(panel,'div','modes');
        for(const name of tabs)
            action(modes,name,()=>{back=false;paint();show('edit',name);}).setAttribute('aria-pressed',String(tab===name));
        const bar=tools();
        const u=action(bar,'Undo',()=>travel(undo,redo));u.id='undo';u.disabled=!undo.length;
        const r=action(bar,'Redo',()=>travel(redo,undo));r.id='redo';r.disabled=!redo.length;
        action(bar,'Reset',()=>{update(blank());selected=null;show('edit');});
        if(tab==='Disc') {
            field('a','Base pigment','color');field('b','Second pigment','color');
            field('mix','Pigment mix');field('grooves','Grooves');field('opacity','Opacity');
            field('finish','Surface','select',['Gloss','Matte','Metallic']);
            field('effect','Music response','select',['Off','Pulse','Pulse + particles']);
            element(panel,'h3','','20 pressings');
            gallery('disc',vinyl,i=>({...pickDisc(i),opacity:i===1?68:96}),i=>thumbnail('disc',i));
        } else if(tab==='Deck') {
            gallery('deck',decks,pickDeck,i=>thumbnail('deck',i));
            field('body','Body','color');field('metal','Hardware','color');field('lamp','Light','color');
        } else if(tab==='Label') {
            field('title','Record title','text').placeholder=title();
            field('by','Artist or personal name','text').placeholder=by();
            field('label','Paper','color');field('radius','Label size');
            field('font','Lettering','select',['Serif','Sans','Typewriter','Handwritten']);
            field('shape','Label cut','select',['Round','Square','Oval']);
            field('mark','Stamp','select',['None','Star','Heart','Music']);
            field('note','Sleeve back','textarea');
            action(tools(),'Flip sleeve',()=>$('flip').click());
        } else if(tab==='Art') {
            paragraph('Use the current song cover or add a photo. PNG, WebP or JPEG, up to 6 MB.');
            const file=element(panel,'input');file.type='file';file.accept='image/jpeg,image/png,image/webp';
            file.style.width='100%';file.ariaLabel='Upload artwork';
            file.onchange=guard(async()=>{
                const image=await upload(file.files[0]);
                if(!signal.aborted) {update({art:image});show('edit');}
            });
            if(d.art) action(tools(),'Remove photo',()=>{update({art:''});show('edit');});
            field('target','Place artwork on','select',['Sleeve','Center label','Full disc','Room (photo only)']);
            field('zoom','Scale');field('turn','Rotation');field('x','Horizontal');field('y','Vertical');
        } else if(tab==='Room') {
            const bar=tools();
            action(bar,'Match song',()=>{update({room:suggest(player.getCurrentTrack())});show('edit');});
            action(bar,'Shuffle room',()=>{update({room:(d.room+1+Math.floor(Math.random()*15))%16});show('edit');});
            field('brightness','Brightness');field('warmth','Warmth');field('weather','Weather');
            field('hour','Lighting','select',['Original','Daylight','Dusk','Night','Local time']);
            gallery('room',rooms,i=>({room:i,target:d.target===3?0:d.target}),i=>{
                const img=surface(250,165);
                if(atlas) img.getContext('2d').drawImage(atlas,i%4*384+5,Math.floor(i/4)*256+4,374,248,0,0,250,165);
                return img;
            });
        } else {
            paragraph('Download a still image without audio. Flip the sleeve to export its other side.');
            const bar=tools();
            action(bar,'Sleeve PNG',()=>download($('sleeve'),'sleeve'));
            action(bar,'Record PNG',()=>download($('disc'),'record'));
            action(bar,'Scene PNG',()=>download(snapshot(root),'session'));
            element(panel,'h3','','Dedication sticker');
            paragraph('Make these two pigments, disc, deck and room available in the dedication composer on this device. No photos, text or audio are included. Select the vinyl sticker there to share it.');
            action(panel,'Use for dedications',()=>{
                onSticker(sticker(d));say('Vinyl sticker ready. Choose it when writing a dedication.');
            },'primary');
        }
    }

    async function save(copy=false) {
        if(loading) await loading;
        const name=title().trim().slice(0,48);
        if(!name) return say('Give your record a title in Label.');
        if(!shelf.loaded) {
            show('shelf');
            return say('Reload your shelf before saving this draft.');
        }
        const pending=d, previous=selected;
        const id=(!copy && selected) || crypto.randomUUID();
        const record={...clean(d),title:name,by:by().slice(0,48),id,v:1};
        const next=[record,...shelf.records.filter(r=>r.id!==id)];
        await shelf.run(next);
        if(signal.aborted) return;
        if(previous===selected) selected=id;
        if(d===pending) { d=clean(record);dirty(); }
        say('Saved “'+name+'” to your account.');
        if(mode==='shelf' && !root.activeElement?.matches('input')) show('shelf');
    }
    function linked(links) {
        if(d.trackIds.length) {
            action(links,'Unlink',()=>{update({trackIds:[]});show('shelf');});
            action(links,'Play linked ('+d.trackIds.length+')',async()=>{
                const ids=d.trackIds,tracks=[];
                for(let i=0;i<ids.length;i+=30) tracks.push(...await player.resolveTracks(ids.slice(i,i+30)));
                if(!tracks.length) return say('These songs are unavailable.');
                if(!signal.aborted && d.trackIds===ids) {
                    player.playList(tracks,0,title());show('');
                }
            });
        }
    }
    function collection() {
        if(!shelf.loaded) {
            if(d.trackIds.length) linked(tools());
            paragraph(shelf.busy?'Opening your shelf…':'Your account shelf is offline. Keep designing here or reload to retry.');
            if(!shelf.busy) action(panel,'Reload shelf',async()=>{
                await shelf.run();show('shelf');
            },'primary');
            return;
        }
        if(player.isPrivate()) paragraph('Private listening is on. Drafts are temporary. Saving here adds this record to your account.');
        field('title','Record title','text').placeholder=title();
        field('collection','Collection','text').placeholder='After class';
        field('favorite','Favorite','checkbox');
        const group=tools();
        action(group,selected?'Update':'Save record',()=>save());
        action(group,'Save a copy',()=>save(true));
        action(group,'New',()=>{selected=null;back=false;update(blank());show('edit','Disc');});
        const links=tools();
        if(!player.isPrivate()) {
            const track=player.getCurrentTrack();
            action(links,'Link song',()=>{update({trackIds:[track.id]});show('shelf');}).disabled=!track;
            action(links,'Link queue',()=>{
                const ids=player.getState().queue.map(t=>t.id);
                if(ids.length>200) return say('Link up to 200 tracks at a time.');
                update({trackIds:ids});show('shelf');
            }).disabled=!track;
        }
        linked(links);
        if(selected) action(tools(),'Delete record',async()=>{
            if(!confirm('Remove this saved record? Your current draft will stay open.')) return;
            const removed=selected;
            await shelf.run(shelf.records.filter(r=>r.id!==removed));
            if(selected===removed) selected=null;
            if(mode==='shelf') show('shelf');
        });
        element(panel,'h3','',shelf.records.length+' / 24 records');
        if(!shelf.records.length) return paragraph('Save your first pressing above. Link a song or queue to replay it later.');
        const filters=element(panel,'select');filters.ariaLabel='Filter shelf';
        filters.add(new Option('All records',''));
        filters.add(new Option('Favorites','*'));
        const names=new Set(shelf.records.map(r=>r.collection).filter(Boolean));
        for(const name of names) filters.add(new Option(name,'c'+name));
        filters.value=filter;
        if(filters.selectedIndex<0) filters.value=filter='';
        filters.onchange=()=>{filter=filters.value;show('shelf');};
        const grid=element(panel,'div','grid');
        for(const record of shelf.records) {
            if(filter && !(filter==='*'?record.favorite:filter==='c'+record.collection)) continue;
            const card=action(grid,record.title,()=>{
                selected=record.id;back=false;update(clean(record));
                if(d.effect) animation.react();
                show('shelf');
            });
            card.setAttribute('aria-pressed',String(selected===record.id));
            const canvas=surface(240);card.prepend(canvas);
            const draw=image=>renderSleeve(canvas,record,record.title,record.by,image,atlas);
            draw(null);
            if(record.art && record.target===0) readImage(record.art).then(draw).catch(()=>{});
            element(card,'span','',(record.favorite?'Favorite · ':'')+vinyl[record.disc][0]);
        }
    }
    function queue() {
        const state=player.getState();
        if(!state.queue.length) paragraph('Start a song from Discover or play a linked record from your shelf.');
        state.queue.forEach((track,i)=>{
            const row=action(panel,(i+1)+'   '+track.title+'  ·  '+track.artist,()=>player.playQueueIndex(i),'track');
            row.setAttribute('aria-pressed',String(i===state.index));
        });
    }
    function mixer() {
        const label=element(panel,'label','','Music');
        const volume=element(label,'input');volume.type='range';volume.id='gain';
        volume.oninput=()=>{bridge.volume(+volume.value/100);audio();};
        action(panel,'Mute',()=>{$('mute').click();audio();},'option').id='silence';
        bridge.sound();
        field('ambience','Ambience');
        field('noise','Sound texture','select',['Follow room','Rain','Surf','Wind']);
        const original=document.getElementById('itSleep');
        if(original) {
            const sleep=element(element(panel,'label','','Sleep timer'),'select');
            for(const option of original.options) sleep.add(new Option(option.text,option.value));
            sleep.value=original.value;
            sleep.onchange=()=>{original.value=sleep.value;original.dispatchEvent(new Event('change'));};
        }
        const motion=element(element(panel,'label','','Still mode'),'input');
        motion.type='checkbox';motion.checked=host.hasAttribute('still');
        motion.onchange=()=>host.toggleAttribute('still',motion.checked);
        if(document.fullscreenEnabled) action(tools(),'Toggle fullscreen',async()=>{
            if(document.fullscreenElement===host) await document.exitFullscreen();
            else await host.requestFullscreen();
        });
        paragraph('Drag the disc to scrub. Tap the tonearm to pause or drop it on a groove. Drag the black dial up or down for volume. Flip the sleeve to see your note.');
    }

    try {
        await loaded;
        dialog.addEventListener('close',dispose,{once:true});
        window.addEventListener('it:before-swap',dispose,{signal});
        window.addEventListener('pagehide',dispose,{signal});
        // Shadow DOM retargets key presses to the host outside the dialog.
        dialog.onkeydown=e=>e.stopPropagation();
        dialog.oncancel=e=>{
            if(dialog.classList.contains('focus')) {e.preventDefault();focus(false);}
            else if(mode) {e.preventDefault();show('');$('room').focus();}
        };
        $('exit').onclick=()=>dialog.close();
        $('restore').onclick=()=>focus(false);
        $('focus').onclick=()=>focus(true);
        $('flip').onclick=()=>{back=!back;paint();};
        $('room').onclick=()=>show('');
        $('scene').onclick=()=>show('edit','Room');
        for(const name of ['edit','shelf','mix','queue']) $(name).onclick=()=>show(mode===name?'':name);
        $('save').onclick=guard(()=>save());
        bridge=connect(root,player,signal,changed);
        $('mute').addEventListener('click',audio);
        animation=animate(root,()=>d,player);
        const timer=setInterval(()=>{if(d.hour===4) scenery($('scenery'),d,atlas,photo);},60000);
        signal.addEventListener('abort',()=>clearInterval(timer),{once:true});
        show('');
        dialog.showModal();
        if(first) say('You found Secret Sessions. This little corner is yours.');
        if(gift) {
            show('shelf');
            say(d.trackIds.length?'A pressing for you. Use Play linked to hear the song.':'A pressing for you. This song is unavailable.');
        }
        atlasPromise??=readImage(urlFor('rooms.webp'));
        atlasPromise.then(img=>{
            if(signal.aborted) return;
            atlas=img;paint();
            if(mode==='edit' && tab==='Room') show('edit');
            if(mode==='shelf' && !panel.contains(root.activeElement)) show('shelf');
        }).catch(()=>{atlasPromise=null;say('Room artwork unavailable. Reopen to retry.');});
        loading=shelf.run().catch(()=>{}).finally(()=>{
            loading=null;
            if(!signal.aborted && mode==='shelf') show('shelf');
        });
    } catch(error) {dispose();throw error;}
}
