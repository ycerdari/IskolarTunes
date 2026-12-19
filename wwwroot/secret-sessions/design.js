// Order is part of the v1 saved format and the compact dedication sticker.
export const vinyl = [
    ['Classic Obsidian','101218','393941'], ['Crystal Clear','93cbd2','f0fffb'],
    ['Cotton Candy','ed8fb8','7ad7f8'], ['Ocean Marble','064777','58e4d9'],
    ['Sunset Pressing','fdb543','cf4158'], ['Cherry Blossom','f6c3d0','c13e69'],
    ['Aurora Borealis','212256','36eac9'], ['Holographic','93c8ff','ffc2e5'],
    ['Liquid Dream','a593dc','5cdecc'], ['Galaxy Dust','100e33','9653c7'],
    ['Retro Cream','edddb6','994636'], ['Matcha Latte','789652','ffefd0'],
    ['Fireworks','1c1f4a','ff695b'], ['Winter Frost','8bc7e9','f2faff'],
    ['Rose Gold','b56857','ffdfca'], ['Stained Glass','146785','d33762'],
    ['Botanical Garden','154934','cfde9a'], ['Y2K Chrome','616cb6','e4e5fd'],
    ['Midnight Jazz','240e1e','af8542'], ['Campus Memories','ffedd1','587389']
];
export const decks = [
    ['Heritage Walnut','995330'], ['Nordic Minimal','f4ede0'], ['Crystal Atelier','8ed5df'],
    ['Retro Pop','f09d91'], ['Nocturne Studio','33353c']
];
export const rooms = ['Rainy Evening','Golden Summer','Winter Haven','Spring Bloom','Autumn Letters',
    'Midnight Jazz','Neon District','Ocean Breeze','Forest Retreat','Morning Café','Retro Bedroom',
    'Cosmic Dreams','Quiet Minimalism','Campus After Hours','Amihan','Daydream Studio'];

export const clamp = (x,min,max) => Math.max(min,Math.min(max,x));
export const pickDisc = disc => ({ disc, a:'#'+vinyl[disc][1], b:'#'+vinyl[disc][2] });
export const pickDeck = deck => ({ deck, body:'#'+decks[deck][1] });
export const blank = () => ({
    ...pickDisc(2), ...pickDeck(0), room:0, label:'#fff1d7', metal:'#ded8c9', lamp:'#ffb560',
    finish:0, grooves:65, opacity:96, radius:32, mix:58, shape:0, font:0, mark:0,
    title:'', by:'', note:'', collection:'', art:'', target:0, zoom:100, x:0, y:0, turn:0,
    brightness:82, warmth:42, weather:40, hour:0, ambience:0, noise:0, effect:0,
    trackIds:[], favorite:false
});
export const limits = {
    disc:[0,19], deck:[0,4], room:[0,15], finish:[0,2], opacity:[28,100], radius:[21,43],
    shape:[0,2], font:[0,3], mark:[0,3], target:[0,3], zoom:[100,300], x:[-100,100],
    y:[-100,100], turn:[-180,180], brightness:[28,120], hour:[0,4], noise:[0,3], effect:[0,2]
};
export const lengths = {title:48,by:48,note:140,collection:28};
export function clean(source = {}) {
    const d = blank();
    for (const [key,value] of Object.entries(d)) {
        const input = source?.[key];
        if (typeof value === 'number' && Number.isInteger(input))
            d[key] = clamp(input,...(limits[key] || [0,100]));
        if (typeof input !== 'string') continue;
        if (key in lengths) d[key] = input.slice(0,lengths[key]);
        if (value[0] === '#' && /^#[0-9a-f]{6}$/i.test(input)) d[key] = input;
        if (key === 'art' && input.length <= 330000 && /^data:image\/jpeg;base64,[A-Za-z0-9+/=]+$/.test(input))
            d.art = input;
    }
    d.favorite = source?.favorite === true;
    if (Array.isArray(source?.trackIds))
        d.trackIds = source.trackIds.filter(id => Number.isSafeInteger(id) && id > 0).slice(0,200);
    return d;
}

export function sticker(d) {
    return ('v1' + String(d.disc).padStart(2,'0') + d.deck + d.room.toString(16)
        + d.a.slice(1) + d.b.slice(1)).toLowerCase();
}

export function unwrap(gift) {
    const s = gift.sticker;
    return clean({ ...pickDeck(+s[4]), disc:+s.slice(2,4), room:parseInt(s[5],16),
        a:'#'+s.slice(6,12), b:'#'+s.slice(12), title:gift.title, by:gift.artist,
        note:gift.note, trackIds:[gift.trackId] });
}

export function suggest(track) {
    const genre = String(track?.genre || '').toLowerCase();
    const rules = [['jazz|soul|blues',5],['pop|reggae',1],['rock|punk',10],['electronic|dance|hip hop',6],
        ['classical|piano',2],['folk|acoustic',8],['ambient|instrumental',11],['lo-fi|lofi',9]];
    return rules.find(([pattern]) => new RegExp(pattern).test(genre))?.[1] ?? 13;
}

export function needleAngle(fraction) {
    // Pivot (946,126), platter (406,390), arm length 621 in deck coordinates.
    const distance = Math.hypot(540,264), radius = 340 - 180 * fraction;
    return Math.atan2(540,264) - Math.acos((distance**2+621**2-radius**2)/(2*distance*621));
}

export function seekFraction(x,y) {
    return clamp((340 - Math.hypot(x-406,y-390))/180,0,1);
}
