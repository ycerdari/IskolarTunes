(function () {
    var theme = 'dark';
    try {
        var saved = localStorage.getItem('it-theme');
        if (saved === 'dark' || saved === 'light') {
            theme = saved;
        }
    } catch (e) { }
    document.documentElement.setAttribute('data-bs-theme', theme);

    // Match tab artwork to the browser background, independent of the page theme.
    // Use the existing Razor URL so installations under a subpath work as well.
    var icon = document.querySelector('link[rel="icon"][sizes="any"]');
    if (icon) {
        var darkIcon = icon.cloneNode(false);
        darkIcon.href = new URL('favicon-dark.ico?v=dinig-1', icon.href).href;
        darkIcon.media = '(prefers-color-scheme: dark)';
        document.querySelectorAll('link[rel="icon"], link[rel="apple-touch-icon"]').forEach(function (link) {
            var url = new URL(link.href);
            url.searchParams.set('v', 'dinig-1');
            link.href = url.href;
            if (link.rel === 'icon') link.media = '(prefers-color-scheme: light)';
        });
        document.head.appendChild(darkIcon);
    }
})();
