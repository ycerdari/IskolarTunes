(function () {
    var redirectPending = false;

    window.itCheckSessionExpired = function (response) {
        if (!response || (response.type !== 'opaqueredirect' && response.status !== 0 && response.status !== 401)) {
            return false;
        }

        if (!redirectPending) {
            window.itOffline?.lock();
        redirectPending = true;
            if (typeof window.itAnnounceStatus === 'function') {
                window.itAnnounceStatus('Your session has expired. Please sign in again.');
            }
            window.setTimeout(function () {
                window.location.href = '/Identity/Account/Login?ReturnUrl=' +
                    encodeURIComponent(window.location.pathname + window.location.search);
            }, 1200);
        }

        return true;
    };
})();
