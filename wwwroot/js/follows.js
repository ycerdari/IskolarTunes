document.addEventListener('submit', async function (event) {
    const form = event.target.closest('form[data-follow]');
    if (!form) return;
    event.preventDefault();
    const button = form.querySelector('button[type="submit"]');
    if (button.disabled) return;
    const status = form.querySelector('[role="status"]');
    const count = form.closest('.it-artist-hero')?.querySelector('[data-follower-count]');
    const desired = form.elements.namedItem('following');
    const token = form.elements.namedItem('__RequestVerificationToken');
    button.disabled = true;
    try {
        const response = await fetch(form.action, {
            method: 'POST', credentials: 'same-origin', redirect: 'manual',
            headers: { Accept: 'application/json', RequestVerificationToken: token.value },
            body: new FormData(form)
        });
        if (window.itCheckSessionExpired(response)) return;
        const result = await response.json();
        if (!response.ok || !result.ok) throw new Error(result.message || 'Could not update follow status.');
        const following = result.data.following;
        desired.value = String(!following);
        button.setAttribute('aria-pressed', String(following));
        button.textContent = following ? 'Following' : 'Follow';
        if (count) count.textContent = result.data.count + (result.data.count === 1 ? ' follower' : ' followers');
        status.textContent = following ? 'Artist followed.' : 'Artist unfollowed.';
    } catch (error) {
        status.textContent = error.message || 'Could not update follow status.';
    } finally {
        button.disabled = false;
    }
});
