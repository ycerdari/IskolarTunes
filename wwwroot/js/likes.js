function ttToken() {
    const el = document.querySelector('input[name="__RequestVerificationToken"]');
    return el ? el.value : '';
}

async function ttPost(url) {
    return fetch(url, {
        method: 'POST',
        credentials: 'same-origin',
        redirect: 'manual',
        headers: { 'RequestVerificationToken': ttToken() }
    });
}

function reportRequestFailure(message) {
    if (window.itFeedback) {
        window.itFeedback.notify(message, 'error');
    } else if (typeof window.itAnnounceStatus === 'function') {
        window.itAnnounceStatus(message);
    } else {
        console.error(message);
    }
}

// Row, journey and dock controls share one in-flight request per track.
const pendingFavorites = new Set();
window.itToggleFavorite = async function (trackId, url) {
    if (pendingFavorites.has(trackId)) return;
    pendingFavorites.add(trackId);
    try {
        const res = await ttPost(url);
        if (window.itCheckSessionExpired(res)) return;
        if (!res.ok) throw new Error('Like request failed with status ' + res.status);
        const body = await res.json();
        const data = body && (body.data || body);
        if (!data || typeof data.liked !== 'boolean' || !Number.isInteger(data.count))
            throw new Error('Like response was invalid');
        window.dispatchEvent(new CustomEvent('favorite:changed', {
            detail: { trackId, liked: data.liked, count: data.count, favoriteCount: data.favoriteCount }
        }));
    } catch (error) {
        reportRequestFailure('Could not update the favorite. Please try again.');
    } finally {
        pendingFavorites.delete(trackId);
    }
};

document.addEventListener('click', async (e) => {
    const target = e.target instanceof Element ? e.target : null;
    const btn = target && target.closest('.tt-like');
    if (!btn) return;
    e.stopPropagation();
    if (btn.disabled) return;
    btn.disabled = true;
    try {
        await window.itToggleFavorite(Number(btn.dataset.trackId), btn.dataset.likeUrl);
    } finally {
        btn.disabled = false;
    }
}, true);

window.addEventListener('favorite:changed', (event) => {
    const detail = event.detail || {};
    if (!Number.isInteger(Number(detail.trackId)) || typeof detail.liked !== 'boolean') return;

    // Queue builders also read metadata on the Play buttons.
    document.querySelectorAll('[data-play="' + Number(detail.trackId) + '"]').forEach((button) => {
        button.dataset.liked = detail.liked ? '1' : '0';
        if (Number.isInteger(detail.count)) button.dataset.likes = String(detail.count);
    });
    document.querySelectorAll('.tt-like').forEach((button) => {
        if (Number(button.dataset.trackId) !== Number(detail.trackId)) return;
        button.classList.toggle('is-liked', detail.liked);
        button.setAttribute('aria-pressed', String(detail.liked));
        button.setAttribute('aria-label', detail.liked ? 'Unlike this track' : 'Like this track');
        const count = button.querySelector('.tt-count');
        if (count && Number.isInteger(detail.count)) count.textContent = String(detail.count);
    });
});

const recordedPlays = new Set();
const pendingPlays = new Map();

function recordPlay(trackId, url) {
    const id = String(trackId);
    if (!id || !url || recordedPlays.has(id)) return Promise.resolve();
    if (pendingPlays.has(id)) return pendingPlays.get(id);

    const request = ttPost(url)
        .then((res) => {
            if (window.itCheckSessionExpired(res)) return;
            if (!res.ok) throw new Error('Play request failed with status ' + res.status);
            recordedPlays.add(id);
        })
        .catch((error) => {
            console.error(error);
            reportRequestFailure('Could not record this play. Please try again.');
        })
        .finally(() => pendingPlays.delete(id));

    pendingPlays.set(id, request);
    return request;
}

document.addEventListener('play', (event) => {
    if (!(event.target instanceof HTMLAudioElement)) return;
    recordPlay(event.target.dataset.trackId, event.target.dataset.playUrl);
}, true);
