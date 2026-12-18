(function () {
    'use strict';

    const bell = document.getElementById('itNotificationBell');
    const dialog = document.getElementById('itNotificationDialog');
    if (!bell || !dialog) return;
    // Artist settings share the persistent listener header. Switch the link and its
    // badge together on both direct loads and partial navigation.
    const studioBell = document.getElementById('studioNotificationBell');
    function syncInbox() {
        if (!studioBell) return;
        const settings = document.querySelector('[data-studio-unread]');
        bell.hidden = !!settings;
        studioBell.hidden = !settings;
        if (!settings) return;
        const count = Number(settings.dataset.studioUnread);
        const badge = studioBell.querySelector('.it-notification-badge');
        badge.hidden = !count;
        badge.textContent = String(count);
        studioBell.setAttribute('aria-label', count ? 'Studio notifications, ' + count + ' unread' : 'Studio notifications');
    }
    syncInbox();
    window.addEventListener('it:init-page', syncInbox);
    const modalHost = dialog.querySelector('[data-notification-host]');
    const badge = bell.querySelector('.it-notification-badge');
    const loading = new WeakMap();
    let countVersion = 0;
    let refreshingCount = false;

    function setCount(count) {
        if (!Number.isInteger(count) || count < 0) return;
        countVersion++;
        badge.hidden = count === 0;
        badge.textContent = String(count);
        bell.setAttribute('aria-label', count ? 'Notifications, ' + count + ' unread' : 'Notifications');
    }

    async function refreshCount() {
        if (bell.hidden || document.hidden || refreshingCount) return;
        refreshingCount = true;
        const version = countVersion;
        try {
            const res = await (window.itRead || fetch)(bell.dataset.countUrl, { credentials: 'same-origin', redirect: 'manual' });
            if (window.itCheckSessionExpired(res) || !res.ok) return;
            const body = await res.json();
            if (version === countVersion && body.ok) setCount(body.data.unreadCount);
        } catch { /* The next visit or refresh retries a background update. */ }
        finally { refreshingCount = false; }
    }

    function pageUrl(tab, page) {
        const url = new URL(bell.href);
        url.searchParams.set('tab', tab);
        url.searchParams.set('page', page);
        return url;
    }

    function closePanel() {
        if (dialog.open) dialog.close();
    }

    async function loadPanel(host, url, focus, adjustLocation = false) {
        loading.get(host)?.abort();
        const controller = new AbortController();
        loading.set(host, controller);
        host.setAttribute('aria-busy', 'true');
        try {
            const res = await (window.itRead || fetch)(url, {
                credentials: 'same-origin', redirect: 'manual', signal: controller.signal,
                headers: { 'X-Notification-Panel': '1' }
            });
            if (window.itCheckSessionExpired(res)) return;
            if (!res.ok) throw new Error();
            const html = await res.text();
            if (controller.signal.aborted || !host.isConnected) return;
            const panel = new DOMParser().parseFromString(html, 'text/html').querySelector('[data-notification-panel]');
            if (!panel) throw new Error();
            host.replaceChildren(panel);
            setCount(Number(panel.dataset.unread));
            if (adjustLocation && host.hasAttribute('data-notification-page')) {
                window.history.replaceState(window.history.state, '', url);
            }
            if (focus) (panel.querySelector(focus) || panel.querySelector('h1')).focus();
        } catch (error) {
            if (controller.signal.aborted) return;
            window.itAnnounceStatus('Could not load notifications. Please try again.');
            if (!host.querySelector('[data-notification-panel]')) {
                const retry = document.createElement('button');
                retry.type = 'button';
                retry.textContent = 'Try again';
                retry.addEventListener('click', () => loadPanel(host, url, focus, adjustLocation));
                host.replaceChildren(retry);
            }
        } finally {
            if (loading.get(host) === controller) {
                host.removeAttribute('aria-busy');
                loading.delete(host);
            }
        }
    }

    async function openTarget(target) {
        if (!target || !target.url) return;
        const url = new URL(target.url, window.location.href);
        if (url.origin !== window.location.origin) return;
        closePanel();
        if (target.kind === 'dedication') {
            await window.itOpenDedication(url.href);
        } else if (target.kind === 'artist' || target.kind === 'track') {
            if (target.kind === 'track') {
                window.itPlayer.addToQueue({ ...target, id: Number(target.id) });
            }
            await window.itNavigate(url.href);
        }
    }

    async function act(button) {
        const panel = button.closest('[data-notification-panel]');
        const host = panel.closest('[data-notification-host]');
        if (panel.dataset.saving || button.disabled) return;
        const action = button.dataset.notificationAction;
        const item = button.closest('[data-notification-id]');
        const params = new URLSearchParams();
        if (item) params.set('id', item.dataset.notificationId);
        if (action === 'open' || action === 'toggle') {
            params.set('read', String(action === 'open' || button.dataset.isRead !== 'true'));
            params.set('open', String(action === 'open'));
        }
        const route = action === 'open' || action === 'toggle' ? 'read' : action;
        const token = panel.querySelector('input[name="__RequestVerificationToken"]').value;
        panel.dataset.saving = 'true';
        button.disabled = true;
        try {
            const res = await fetch(panel.dataset.listUrl + '/' + route, {
                method: 'POST', credentials: 'same-origin', redirect: 'manual',
                headers: { 'RequestVerificationToken': token }, body: params
            });
            if (window.itCheckSessionExpired(res)) return;
            const result = await res.json();
            if (!res.ok || !result.ok) throw new Error(result.message || 'Could not update the notification.');
            setCount(result.data.unreadCount);
            // A completed write still updates the badge if the user meanwhile closed or left this panel.
            if (!panel.isConnected || (host === modalHost && !dialog.open)) return;
            const target = action === 'open' && result.data.target;
            if (target) {
                await openTarget(target);
                if (!host.hasAttribute('data-notification-page') || target.kind !== 'dedication') return;
            }
            const page = Number(panel.dataset.page);
            const leavesList = action === 'remove' || (panel.dataset.tab === 'unread' && ['readall', 'open', 'toggle'].includes(action));
            const nextPage = leavesList && panel.querySelectorAll('[data-notification-id]').length === 1 ? Math.max(1, page - 1) : page;
            const focus = target ? null : (item
                ? '[data-notification-id="' + item.dataset.notificationId + '"] [data-notification-action="' + action + '"]'
                : '[data-notification-list][aria-current]');
            await loadPanel(host, pageUrl(panel.dataset.tab, nextPage), focus, true);
        } catch (error) {
            window.itAnnounceStatus(error.message || 'Could not update the notification. Please try again.');
        } finally {
            delete panel.dataset.saving;
            button.disabled = false;
        }
    }

    bell.addEventListener('click', event => {
        if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || typeof dialog.showModal !== 'function') return;
        event.preventDefault();
        if (dialog.open) return;
        modalHost.textContent = 'Loading notifications…';
        dialog.showModal();
        bell.setAttribute('aria-expanded', 'true');
        loadPanel(modalHost, pageUrl('all', 1), null);
    });
    dialog.querySelector('[data-notification-close]').addEventListener('click', closePanel);
    dialog.addEventListener('close', () => {
        bell.setAttribute('aria-expanded', 'false');
        loading.get(modalHost)?.abort();
    });
    document.addEventListener('click', event => {
        const el = event.target instanceof Element ? event.target : null;
        const panel = el?.closest('[data-notification-panel]');
        if (!panel) return;
        const link = el.closest('[data-notification-list]');
        if (link) {
            if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
            event.preventDefault();
            loadPanel(panel.closest('[data-notification-host]'), link.href, '[data-notification-list][aria-current]', true);
            return;
        }
        const button = el.closest('[data-notification-action]');
        if (button) act(button);
    });
    document.addEventListener('visibilitychange', refreshCount);
    window.addEventListener('it:init-page', refreshCount);
    window.addEventListener('focus', refreshCount);
    window.setInterval(refreshCount, 60000);
})();
