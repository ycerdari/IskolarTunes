import { surface } from './art.js';

const modes = ['rain','light','snow','bloom','leaf','light','rain','light',
    'leaf','light','light','stars','light','light','rain','bloom'];

export function scenery(canvas,d,atlas,photo) {
    const c=canvas.getContext('2d');
    const time=d.hour===4 ? new Date().getHours() : null;
    const hour=time===null ? d.hour : time<7||time>=20 ? 3 : time>=17 ? 2 : 1;
    c.fillStyle='#41342a';
    c.fillRect(0,0,1200,800);
    if (photo && d.target===3) {
        c.save();
        const z=Math.max(1200/photo.width,800/photo.height)*d.zoom/100;
        c.translate(600+6*d.x,400+4*d.y);
        c.rotate(d.turn*Math.PI/180);
        c.drawImage(photo,-photo.width*z/2,-photo.height*z/2,photo.width*z,photo.height*z);
        c.restore();
    } else if (atlas) {
        c.drawImage(atlas,d.room%4*384+5,Math.floor(d.room/4)*256+4,374,248,0,0,1200,800);
    }
    c.fillStyle=['#0000','#ffeecd30','#d4652547','#071a46a8'][hour];
    c.fillRect(0,0,1200,800);
    c.fillStyle=d.warmth<50?'#2667bd':'#f58232';
    c.globalAlpha=Math.abs(d.warmth-50)/160;
    c.fillRect(0,0,1200,800);
    c.globalAlpha=1;
    canvas.style.filter='blur(2px) brightness('+d.brightness+'%)';
}

// Generate sound textures locally. Never route the song through this context.
export class Ambience {
    set(d,playing) {
        if (!d.ambience && !this.ctx) return;
        const type=d.noise || ([0,6,14].includes(d.room)?1:[1,7].includes(d.room)?2:3);
        if (!this.ctx) {
            const ctx=this.ctx=new AudioContext();
            this.gain=ctx.createGain();
            this.gain.gain.value=0;
            this.gain.connect(ctx.destination);
            const buffer=ctx.createBuffer(1,ctx.sampleRate*8,ctx.sampleRate);
            const channel=buffer.getChannelData(0);
            for(let i=0;i<channel.length;i++) channel[i]=Math.random()*2-1;
            const source=ctx.createBufferSource();
            source.loop=true;source.buffer=buffer;
            this.filter=ctx.createBiquadFilter();
            this.filter.type='lowpass';
            source.connect(this.filter).connect(this.gain);
            source.start();
            const wave=ctx.createOscillator();
            this.modulation=ctx.createGain();
            wave.frequency.value=.125;
            wave.connect(this.modulation).connect(this.filter.frequency);
            wave.start();
        }
        const ctx=this.ctx;
        if (playing && d.ambience && ctx.state==='suspended') ctx.resume().catch(()=>{});
        this.filter.frequency.value=[0,3700,700,350][type];
        this.modulation.gain.value=[0,220,490,120][type];
        this.gain.gain.setTargetAtTime(playing?d.ambience/480:0,ctx.currentTime,.12);
    }
    dispose() { this.ctx?.close(); }
}

export function animate(root,getDesign,player) {
    const canvas=root.querySelector('#particles'), c=canvas.getContext('2d');
    const led=root.querySelector('#led'), disc=root.querySelector('#disc');
    const reduced=matchMedia('(prefers-reduced-motion: reduce)');
    const particles=Array.from({length:145},()=>[Math.random(),Math.random(),.5+Math.random()]);
    const bins=new Uint8Array(128);
    let analyzer,frame,last=0,angle=0,elapsed=0;
    function render(t) {
        frame=requestAnimationFrame(render);
        if (t-last<32) return;
        const dt=Math.min(80,t-last);
        elapsed+=dt;
        last=t;
        const d=getDesign(), playing=player.isPlaying();
        const still=reduced.matches || root.host.hasAttribute('still');
        if (!still && playing && !disc.matches(':active')) angle=(angle+dt/5.4)%360;
        disc.style.transform='rotate('+angle+'deg)';
        c.clearRect(0,0,1200,800);
        let pulse=.3;
        if (playing && !still && d.effect) {
            if (analyzer) {
                analyzer.getByteFrequencyData(bins);
                pulse=(bins[1]+bins[3]+bins[6])/765;
            } else pulse=.45+.25*Math.sin(t/540);
        }
        const glow=playing ? d.lamp : 'transparent';
        led.style.background=glow;
        led.style.boxShadow='0 0 12px 4px '+glow;
        disc.style.filter=d.effect && playing ? 'drop-shadow(0 0 '+(6+pulse*24)+'px '+d.lamp+'90)' : '';
        if (still || !d.weather) return;
        const mode=modes[d.room];
        for(let i=0;i<d.weather*(d.effect===2?1+pulse*.42:1);i++) {
            const [u,v,s]=particles[i], rain=mode==='rain', light=mode==='light'||mode==='stars';
            const y=(v*800+elapsed*s*(rain?.46:light?.006:.045))%800;
            const x=u*1200+Math.sin(elapsed/2200+i)*(rain?3:34);
            c.fillStyle=mode==='leaf'?'#df9b40':mode==='bloom'?'#ffacc5':light?'#ffe4ab':'#fff';
            c.globalAlpha=rain?.35:.36+.23*Math.sin(elapsed/555+i);
            c.beginPath();
            c.ellipse(x,y,rain?.7:s*2,rain?13:mode==='bloom'||mode==='leaf'?7:s*2,rain?.13:i+elapsed/1500,0,Math.PI*2);
            c.fill();
        }
    }
    frame=requestAnimationFrame(render);
    return {
        // Only opt into the existing player's analyzer after an explicit gesture.
        react() { try { analyzer=player.spectrum?.(); } catch { analyzer=null; } },
        stop() { cancelAnimationFrame(frame); }
    };
}

export function snapshot(root) {
    const result=surface(1600,1000), c=result.getContext('2d');
    const background=root.querySelector('#scenery');
    c.filter=background.style.filter;
    c.drawImage(background,0,0,1600,1000);
    c.filter='none';
    c.fillStyle='#140e0740'; c.fillRect(0,0,1600,1000);
    c.save();c.translate(425,490);c.rotate(-.08);
    c.drawImage(root.querySelector('#sleeve'),-323,-323,646,646);c.restore();
    c.save();c.translate(637,195);c.scale(.82,.82);
    c.drawImage(root.querySelector('#plinth'),0,0);
    const disc=root.querySelector('#disc');
    c.globalAlpha=Number(disc.style.opacity)||1;
    c.drawImage(disc,50,34,713,713);
    c.globalAlpha=1;
    function dial(x,y,r,fill) {
        c.beginPath();c.arc(x,y,r,0,2*Math.PI);c.fillStyle=fill;c.fill();
    }
    dial(804,605,7,root.querySelector('#led').style.background || '#333');
    dial(869,674,50,'#222');dial(869,674,46,'#c5c6c4');
    dial(1006,675,55,'#201f20');dial(1006,675,50,'#383837');
    c.fillStyle='#171817';c.fillRect(857,658,8,32);c.fillRect(873,658,8,32);
    c.save();c.translate(1006,675);
    c.rotate((Number(root.querySelector('#volume').value)*2.7-135)*Math.PI/180);
    c.fillStyle='#fff';c.fillRect(-3,-49,6,37);c.restore();
    c.fillStyle='#d5cbbf';c.beginPath();c.arc(406,390,10,0,Math.PI*2);c.fill();
    c.translate(946,126);
    const arm=root.querySelector('#arm');
    c.rotate(Number(arm.dataset.angle)||0);
    c.drawImage(arm,-80,-105);c.restore();
    return result;
}
