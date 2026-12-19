import { decks, rooms, vinyl } from './design.js';

const tau = 2*Math.PI;
const fonts = ['Georgia,serif','Arial,sans-serif','monospace','cursive'];
export function surface(width,height=width) {
    const canvas = document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    return canvas;
}
function circle(c,x,y,r,color) {
    c.beginPath();
    c.arc(x,y,r,0,tau);
    if (color) { c.fillStyle = color; c.fill(); }
}
function box(c,x,y,w,h,r,fill) {
    c.beginPath();
    c.roundRect(x,y,w,h,r);
    c.fillStyle = fill;
    c.fill();
}
function gradient(g,...colors) {
    colors.forEach((color,i) => g.addColorStop(i/(colors.length-1),color));
    return g;
}
function seed(value) {
    return () => ((value = Math.imul(1664525,value)+1013904223 >>> 0) / 4294967296);
}
function text(c,value,x,y,size,color,width,font=0,align='center') {
    c.fillStyle = color;
    c.textAlign = align;
    c.font = 'bold '+size+'px '+fonts[font];
    c.fillText(value,x,y,width);
}
function ink(hex) {
    const [r,g,b] = hex.slice(1).match(/../g).map(v=>parseInt(v,16));
    return r*.299+g*.587+b*.114 > 145 ? '#221e1b' : '#fff7de';
}
function picture(c,img,d,size) {
    if (!img) return;
    c.save();
    c.translate(size*d.x/200,size*d.y/200);
    c.rotate(d.turn*Math.PI/180);
    const z = size*d.zoom/100/Math.min(img.width,img.height);
    c.scale(z,z);
    c.drawImage(img,-img.width/2,-img.height/2);
    c.restore();
}

function pattern(c,d) {
    const {disc:i,a,b} = d;
    const rand = seed(163);
    const mix = d.mix/100;
    const base = c.createLinearGradient(-360,-300,360,300);
    base.addColorStop(0,a);
    base.addColorStop(.97-.94*mix,b);
    base.addColorStop(1,i===4 ? '#7a295a' : a);
    circle(c,0,0,448,base);
    if ([7,14,17].includes(i)) {
        const stops = i===7 ? [a,'#c5ffe6',b,'#fff7a1',a,'#f698f2',a] : [a,b,a,'#fff',a,b,a];
        circle(c,0,0,448,gradient(c.createConicGradient(mix*tau,0,0),...stops));
    }
    if ([2,3,6,8,11].includes(i)) {
        // Flowing pigment bands made of dense, slightly offset ink lines.
        const frequency = [0,0,3,9,2,0,4,0,6,0,0,5][i];
        for (let j=-570;j<570;j+=2) {
            c.beginPath();
            for (let x=-460;x<=460;x+=6) {
                const y = j+Math.sin(x*frequency/170+j/62)*42*Math.sin(j/43)
                    + Math.cos(j/115+x/93)*72;
                c.lineTo(x,y);
            }
            c.lineWidth = i===6 ? 8 : 3;
            c.globalAlpha = .25+rand()*.32;
            c.strokeStyle = rand() < .11 ? '#fffcef' : Math.sin(j/24)>mix*2-1 ? a : b;
            c.stroke();
        }
        c.globalAlpha = 1;
    }
    if (i===15) {
        for (let j=0;j<48;j++) {
            c.rotate(tau/48);
            c.beginPath();
            c.moveTo(0,0); c.lineTo(0,460); c.lineTo(65,460);
            c.closePath();
            c.fillStyle = [a,b,'#ffca67','#86d5c9','#543869'][Math.floor(rand()*5)];
            c.fill(); c.lineWidth=5; c.strokeStyle='#282937'; c.stroke();
        }
    }
    if ([5,9,12,13,16,19].includes(i)) {
        for (let j=0;j<(i===9?1600:130);j++) {
            const x = rand()*900-450, y = rand()*900-450;
            c.save();
            c.translate(x,y);
            c.rotate(rand()*tau);
            c.globalAlpha = .32+rand()*.65;
            const paint = [b,'#fff9de',a,i===12?'#ffc658':b][j%4];
            if (i===5 || i===16) {
                const length = 5+rand()*24;
                for (let k=0;k<(i===5?5:1);k++) {
                    c.rotate(tau/5);
                    c.fillStyle=paint;
                    c.beginPath(); c.ellipse(0,length,length*.5,length,0,0,tau); c.fill();
                }
            } else if (i===13) {
                for (let k=0;k<6;k++) {
                    c.rotate(tau/6);
                    box(c,0,0,2,rand()*46,1,paint);
                }
            } else if (i===19) {
                box(c,0,0,34,46,1,'#fff7de');box(c,3,3,28,31,1,paint);
            } else {
                circle(c,0,0,rand()*(i===9?2:16)+.5,paint);
                if (i===12) box(c,0,0,3,rand()*114,1,paint);
            }
            c.restore();
        }
    }
    if ([1,10,18].includes(i)) {
        for (let j=0;j<8;j++) {
            circle(c,0,0,185+j*35);
            c.lineWidth = j%3 ? 2 : 11;
            c.strokeStyle = i===1 ? '#ffffff80' : i===10 ? a : b;
            c.stroke();
        }
    }
}

export function renderDisc(canvas,d,title,by,img) {
    const c = canvas.getContext('2d');
    c.clearRect(0,0,900,900); c.save(); c.translate(450,450);
    circle(c,0,0,448); c.clip();
    pattern(c,d);
    if (d.target===2) picture(c,img,d,900);
    for (let j=190;j<440;j+=2) {
        circle(c,0,0,j);
        c.strokeStyle = j%4 ? '#ffffff' : '#060710';
        c.globalAlpha = d.grooves/100*(j%46===0 ? .64 : .21);
        c.lineWidth = j%46===0 ? 3 : 1; c.stroke();
    }
    c.globalAlpha=1;
    circle(c,0,0,446);
    c.lineWidth=5; c.strokeStyle='#1119';c.stroke();
    if (d.finish!==1) {
        const light=gradient(c.createConicGradient(.45,0,0),'#fff0','#ffffff68','#0002','#fff0','#fff0','#fff5','#0003','#fff0','#fff0');
        c.globalAlpha=d.finish===2 ? 1 : .53;
        circle(c,0,0,448,light);c.globalAlpha=1;
    }
    const r=4.48*d.radius;
    c.scale(r/150,r/150);
    c.save();
    if (d.shape===0) circle(c,0,0,150,d.label);
    if (d.shape===1) box(c,-112,-112,224,224,12,d.label);
    if (d.shape===2) box(c,-148,-104,296,208,99,d.label);
    c.clip();
    if (d.target===1 && img) {
        picture(c,img,d,300);
        c.fillStyle=d.label+'99';c.fillRect(-150,-150,300,300);
    }
    const color=ink(d.label);
    text(c,title,0,-47,33,color,202,d.font);
    text(c,by,0,62,22,color,193,d.font);
    text(c,'SIDE A    •    33 ⅓',0,88,12,color,154,2);
    if (d.mark) text(c,['','✦','♡','♪'][d.mark],0,-80,24,color,52);
    c.restore();c.restore();
}

export function renderSleeve(canvas,d,title,by,img,atlas,back=false) {
    const c=canvas.getContext('2d');
    c.save();
    c.scale(canvas.width/800,canvas.height/800);
    c.fillStyle=d.label; c.fillRect(0,0,800,800);
    const color=ink(d.label);
    text(c,'I S K O L A R T U N E S',40,51,19,color,380,2,'left');
    text(c,'SS    /    '+String(d.disc+1).padStart(2,'0'),753,51,18,color,150,2,'right');
    c.save();
    c.beginPath();c.rect(40,85,720,535);c.clip();
    c.translate(400,352);
    if (!back) {
        if (atlas) c.drawImage(atlas,(d.room%4)*384+5,Math.floor(d.room/4)*256+5,374,246,-420,-270,840,540);
        if (d.target===0) picture(c,img,d,720);
        const wash=gradient(c.createLinearGradient(0,-268,0,270),'#0000','#0000','#08091199');
        c.fillStyle=wash;c.fillRect(-360,-270,720,540);
        text(c,rooms[d.room].toUpperCase(),-331,229,20,'#fff',600,2,'left');
    } else {
        c.fillStyle=d.a; c.fillRect(-360,-270,720,540);
        const lines=(d.note || 'Write a note in the Atelier.').replace(/\s+/gu,' ').match(/.{1,28}(?:\s|$)|.{1,28}/gu) || [];
        lines.slice(0,8).forEach((line,i)=>text(c,line,-310,-145+i*53,36,ink(d.a),610,d.font,'left'));
    }
    c.restore();
    text(c,title,40,699,65,color,711,d.font,'left');
    text(c,by,42,751,29,color,682,1,'left');
    c.fillStyle=gradient(c.createLinearGradient(0,0,31,0),'#0005','#fff3','#0000');
    c.fillRect(0,0,32,800);c.restore();
}

export function renderDeck(canvas,d) {
    const c=canvas.getContext('2d'), i=d.deck, paint=d.body;
    const rand=seed(52);
    c.clearRect(0,0,1100,780);
    c.save();
    box(c,2,2,1096,776,[26,8,50,120,18][i],paint+(i===2?'62':'ff'));
    c.clip();
    c.fillStyle=gradient(c.createLinearGradient(0,0,300,780),'#fff3','#0001','#0005');c.fillRect(0,0,1100,780);
    if (i===0) {
        for (let j=0;j<1300;j++) {
            const y=rand()*780;
            c.beginPath(); c.moveTo(0,y); c.bezierCurveTo(600,y-16,610,y+25,1100,y+rand()*8);
            c.strokeStyle=j%3?'#290b001c':'#ffd39129';c.lineWidth=rand()*3;c.stroke();
        }
    }
    if (i===2) {
        box(c,18,18,1064,744,36,'#fff1');
        c.lineWidth=7;c.strokeStyle='#fffa';c.stroke();
        for(const x of [64,1036]) for(const y of [65,714]) circle(c,x,y,23,d.metal);
    }
    if (i===3) {
        box(c,10,10,1080,760,108,'#fff1');c.lineWidth=8;c.strokeStyle='#fff7';c.stroke();
        for(let j=0;j<12;j++) box(c,945,340+j*17,87,8,4,'#0006');
    }
    if (i===4) {
        for(let j=0;j<780;j+=3) box(c,0,j,1100,1,0,'#fff1');
        box(c,1011,274,27,319,6,'#121212');
        box(c,993,379,62,36,4,d.metal);
        for(let j=0;j<33;j++) box(c,1050,276+j*9, j%4?11:20,2,0,d.metal);
    }
    const steel=gradient(c.createLinearGradient(30,0,788,780),d.metal,'#282c32',d.metal,'#151718',d.metal);
    circle(c,406,390,377,'#141619');circle(c,406,390,374,steel);
    circle(c,406,390,365,i===1?'#ddd1b8':'#292729');
    if (i===4 || i===0) {
        for(let j=0;j<240;j++) circle(c,406+369*Math.cos(tau*j/240),390+369*Math.sin(tau*j/240),2.7,'#ffffffc9');
    }
    if (i===1) box(c,885,30,120,550,58,'#0001');
    circle(c,946,126,78,'#0b0e11'); circle(c,946,126,70,d.metal);circle(c,946,126,63,'#161719');
    text(c,'ISKO   /   33',951,600,18,ink(paint),170,2);
    text(c,decks[i][0],952,746,17,ink(paint),180,1);
    c.restore();
}

export function renderArm(canvas,d) {
    const c=canvas.getContext('2d');
    c.clearRect(0,0,160,770);
    const metal=gradient(c.createLinearGradient(64,0,96,0),'#161718',d.metal,'#fff',d.metal,'#171818');
    if(d.deck===3) {
        c.beginPath();c.moveTo(80,26);c.lineTo(80,185);
        c.bezierCurveTo(80,355,17,420,80,599);
        for(const [width,color] of [[31,'#272725'],[24,d.metal],[8,'#fff9']]) {
            c.lineWidth=width;c.strokeStyle=color;c.stroke();
        }
    } else {
        box(c,66,26,28,589,8,metal);
        if(d.deck===4) box(c,68,167,24,419,6,'#232427');
    }
    box(c,46,5,68,67,7,'#1d2024');
    for(let j=0;j<9;j++) box(c,47,10+j*6,66,2,1,d.metal);
    circle(c,80,105,49,'#191b1c');circle(c,80,105,43,metal);circle(c,80,105,31,'#25272a');
    circle(c,80,105,7,d.metal);
    c.save();c.translate(80,584);
    box(c,-10,0,20,120,9,metal);
    box(c,-23,70,46,77,5,d.deck===1?'#faf1de':'#15161a');
    box(c,-16,136,32,12,2,d.lamp);
    circle(c,0,91,5,d.metal);
    c.restore();
}
