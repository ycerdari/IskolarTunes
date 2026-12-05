(function () {
    var theme = 'dark';
    try {
        var saved = localStorage.getItem('it-theme');
        if (saved === 'dark' || saved === 'light') {
            theme = saved;
        }
    } catch (e) { }
    document.documentElement.setAttribute('data-bs-theme', theme);
})();