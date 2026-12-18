// The listener player is disabled for guests. Only one excerpt should play at a time.
document.addEventListener('play', event => {
    if (!event.target.matches?.('.guest-music audio')) return;
    for (const clip of document.querySelectorAll('.guest-music audio'))
        if (clip !== event.target) clip.pause();
}, true);
