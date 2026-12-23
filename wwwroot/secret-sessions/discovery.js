// This tiny entry point stays alive across partial navigation. No player UI or art yet.
const config = document.getElementById('ss-entry');
const listener = document.getElementById('itPersistentPlayer').dataset.listener;
const key = 'it.secret.v1.' + listener;
let unlocked = false, opening = false, lastSticker;
try {
    unlocked = localStorage.getItem(key) === 'open';
    lastSticker = localStorage.getItem(key + '.sticker');
} catch { /* Private browsing may only retain the unlock in memory. */ }

const valid = value => /^v1[01]\d[0-4][a-f0-9]{13}$/.test(value);
function ready() {
    for (const slot of document.querySelectorAll('[data-vinyl-spot], [data-vinyl-return]')) {
        if (!slot.firstElementChild && (unlocked || slot.hasAttribute('data-vinyl-spot'))) pin(slot);
        if (unlocked && slot.firstElementChild) slot.firstElementChild.ariaLabel = 'Open Secret Sessions';
    }
    for (const choice of document.querySelectorAll('[data-pressing-choice]')) {
        const input = choice.querySelector('input');
        if (!input.defaultChecked && valid(lastSticker) && !input.checked) {
            input.value = lastSticker;
            choice.hidden = false;
        }
    }
    for (const gift of document.querySelectorAll('[data-pressing][hidden]')) {
        if (!valid(gift.dataset.pressing)) continue;
        gift.hidden = false;
        gift.addEventListener('click', () => {
            const dialog = gift.closest('dialog');
            const song = dialog.querySelector('[data-ded-play]');
            openRoom({ sticker: gift.dataset.pressing, title: song?.dataset.title,
                artist: song?.dataset.artist, trackId: Number(song?.dataset.dedPlay),
                note: dialog.querySelector('.ded-letter')?.textContent });
        });
    }
}

async function openRoom(gift) {
    if (opening) return;
    opening = true;
    try {
        const { enter } = await import('./studio.js');
        await enter({ key, gift, first: !unlocked, url: config.dataset.shelfUrl,
            onSticker(value) {
                lastSticker = value;
                try { localStorage.setItem(key + '.sticker', value); } catch {}
                ready();
            }
        });
        unlocked = true;
        try { localStorage.setItem(key, 'open'); } catch {}
        ready();
    } catch (error) {
        console.error('Secret Sessions', error);
        window.itAnnounceStatus?.('Could not open the record. Please try again.');
    } finally { opening = false; }
}

function pin(slot) {
    const button = document.createElement('button');
    button.type = 'button';
    button.ariaLabel = 'Record pin. Hold for two seconds or activate three times.';
    button.innerHTML = `<svg width="29" height="29" viewBox="0 0 30 30" aria-hidden="true">
        <circle cx="15" cy="15" r="14" fill="#191a1a" stroke="#efdfbc"/>
        <path d="M5 14a10 10 0 0 1 8-9m12 11a10 10 0 0 1-8 9" fill="none" stroke="#99968e" stroke-width="2"/>
        <circle cx="15" cy="15" r="5" fill="#e2a35a"/><circle cx="15" cy="15" r="1.6"/></svg>`;
    let timer, count = 0, last = 0, held = false;
    button.onpointerdown = e => {
        if (!e.isPrimary || e.button !== 0) return;
        held = false;
        timer = setTimeout(() => {
            if (!button.isConnected) return;
            held = true;
            openRoom();
        }, 2000);
    };
    for (const name of ['pointerup','pointercancel','pointerleave','blur'])
        button.addEventListener(name, () => clearTimeout(timer));
    button.onclick = e => {
        if (held && e.detail) { held = false; return; }
        const now = performance.now();
        count = now - last > 1300 ? 1 : count + 1;
        last = now;
        if (unlocked || count >= 3) { count = 0; openRoom(); }
        else button.querySelector('svg').style.transform = `rotate(${count * 60}deg)`;
    };
    slot.append(button);
}

window.addEventListener('it:dedication-ready', ready);
window.addEventListener('it:init-page', ready);
ready();
