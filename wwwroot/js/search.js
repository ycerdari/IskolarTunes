(function () {
    'use strict';

    var form = document.getElementById('itSearchForm');
    var input = document.getElementById('itSearchInput');
    var historyPanel = document.getElementById('itSearchHistory');
    var listener = document.getElementById('itPersistentPlayer')?.dataset?.listener;
    var historyKey = 'it-search-history' + (listener ? ':' + listener : '');
    var searchTimer = null;
    var typeahead = null;
    function cancelTypeahead() {
        typeahead?.abort();
        typeahead = null;
    }
    function replaceResults(url) {
        if (!window.itNavigate) { window.location.href = url; return; }
        var options = { method: 'GET' };
        if (typeof AbortController !== 'undefined') {
            typeahead = new AbortController();
            options.signal = typeahead.signal;
        }
        window.itNavigate(url, options, 'replace');
    }
    var historyTimer = null;
    var lastAutoSaved = null;
    var historySettleMs = 1500;

    if (!form || !input || !historyPanel) return;

    // Leaving via a link or Back must win over an unsent typeahead request.
    window.addEventListener('it:navigation-start', function () {
        cancelTypeahead();
        clearTimeout(searchTimer);
        clearTimeout(historyTimer);
        searchTimer = historyTimer = null;
    });

    function historyIsPrivate() {
        return listener === 'guest' || !!window.itPlayer?.isPrivate?.();
    }

    function readHistory() {
        if (historyIsPrivate()) return [];
        try {
            var value = JSON.parse(localStorage.getItem(historyKey) || '[]');
            if (!Array.isArray(value)) return [];
            var seen = new Set();
            return value.reduce(function (entries, item) {
                if (typeof item !== 'string') return entries;
                var query = item.trim();
                var key = query.toLowerCase();
                if (!query || seen.has(key)) return entries;
                seen.add(key);
                entries.push(query);
                return entries;
            }, []);
        } catch (error) {
            console.error('Could not read search history.', error);
            return [];
        }
    }

    function isTypingStep(previous, next) {
        var a = previous.toLocaleLowerCase();
        var b = next.toLocaleLowerCase();
        return a !== b && (b.indexOf(a) === 0 || a.indexOf(b) === 0);
    }

    // History records searches the person finished, not every step of typing one.
    // A search that only extends or trims the previous automatic entry replaces it.
    function saveHistory(query, automatic) {
        if (historyIsPrivate()) return;
        var normalized = query.trim();
        if (!normalized) return;
        var replaced = lastAutoSaved;
        var entries = readHistory().filter(function (item) {
            if (item.toLocaleLowerCase() === normalized.toLocaleLowerCase()) return false;
            return !(replaced && isTypingStep(replaced, normalized) && item.toLocaleLowerCase() === replaced.toLocaleLowerCase());
        });
        lastAutoSaved = automatic ? normalized : null;
        entries.unshift(normalized);
        try { localStorage.setItem(historyKey, JSON.stringify(entries.slice(0, 100))); }
        catch (error) { console.error('Could not save search history.', error); }
    }

    function searchUrl(query) {
        var target = new URL(form.action, window.location.href);
        target.search = '';
        target.searchParams.set('q', query);
        return target.pathname + target.search;
    }

    function closeHistory() {
        historyPanel.hidden = true;
        input.setAttribute('aria-expanded', 'false');
    }

    function renderHistory() {
        historyPanel.replaceChildren();
        if (historyIsPrivate()) return closeHistory();
        readHistory().slice(0, 3).forEach(function (query) {
            var item = document.createElement('button');
            item.type = 'button';
            item.className = 'it-search-history-item';
            item.textContent = query;
            item.setAttribute('aria-label', 'Search for ' + query);
            item.addEventListener('click', function () {
                input.value = query;
                form.requestSubmit();
            });
            historyPanel.appendChild(item);
        });

        var all = document.createElement('a');
        all.className = 'it-search-history-all';
        all.href = '/search/history';
        all.setAttribute('data-nav', 'true');
        all.textContent = 'See all history';
        all.addEventListener('click', closeHistory);
        historyPanel.appendChild(all);
        historyPanel.hidden = false;
        input.setAttribute('aria-expanded', 'true');
    }

    function syncInputWithLocation() {
        if (document.activeElement === input && searchTimer) return;
        var current = new URL(window.location.href);
        input.value = current.pathname.toLowerCase() === '/search' ? (current.searchParams.get('q') || '') : '';
    }

    input.addEventListener('focus', renderHistory);
    input.addEventListener('click', renderHistory);
    input.addEventListener('keydown', function (event) {
        if (event.key === 'Escape') closeHistory();
        if (event.key === 'Enter' && searchTimer) {
            clearTimeout(searchTimer);
            searchTimer = null;
        }
    });

    input.addEventListener('input', function (event) {
        cancelTypeahead();
        if (searchTimer) { clearTimeout(searchTimer); searchTimer = null; }
        if (historyTimer) { clearTimeout(historyTimer); historyTimer = null; }
        if (event.isComposing) return;
        var query = input.value.trim();
        if (!query) {
            renderHistory();
            if (new URL(window.location.href).pathname.toLowerCase() === '/search') {
                searchTimer = setTimeout(function () {
                    searchTimer = null;
                    replaceResults('/');
                }, 250);
            }
            return;
        }

        closeHistory();
        if (listener === 'guest' && query.length < 2) return;
        var canRemember = !historyIsPrivate();
        searchTimer = setTimeout(function () {
            searchTimer = null;
            var url = searchUrl(query);
            historyTimer = setTimeout(function () {
                historyTimer = null;
                if (canRemember && input.value.trim() === query) saveHistory(query, true);
            }, historySettleMs);
            replaceResults(url);
        }, 250);
    });

    form.addEventListener('submit', function (event) {
        cancelTypeahead();
        if (searchTimer) {
            clearTimeout(searchTimer);
            searchTimer = null;
        }
        if (historyTimer) {
            clearTimeout(historyTimer);
            historyTimer = null;
        }
        var query = input.value.trim();
        if (!query) {
            event.preventDefault();
            closeHistory();
            if (window.itNavigate) window.itNavigate('/', { method: 'GET' }, 'replace');
            else window.location.href = '/';
            return;
        }
        input.value = query;
        saveHistory(query);
        closeHistory();
    });

    document.addEventListener('click', function (event) {
        if (!form.parentElement.contains(event.target)) closeHistory();
    });
    document.addEventListener('keydown', function (event) {
        if (event.key === 'Escape') closeHistory();
    });
    window.addEventListener('it:init-page', syncInputWithLocation);
    window.addEventListener('popstate', syncInputWithLocation);

    function renderFullHistory() {
        var list = document.getElementById('itSearchHistoryAll');
        var empty = document.getElementById('itSearchHistoryEmpty');
        var count = document.getElementById('itSearchHistoryCount');
        if (!list || !empty) return;
        var clear = document.getElementById('itClearSearches');
        if (clear) clear.onclick = async function () {
            const title = 'Clear your search history on this device?';
            const confirmed = window.itFeedback
                ? await window.itFeedback.ask(title, 'This will erase your recent searches on this device.', 'Clear history')
                : window.confirm(title);
            if (!confirmed) return;
            try { localStorage.removeItem(historyKey); }
            catch (_) { window.itAnnounceStatus?.('Could not clear searches on this device.'); return; }
            renderFullHistory();
        };
        list.replaceChildren();
        var entries = readHistory();
        if (clear) clear.hidden = historyIsPrivate() || entries.length === 0;
        empty.textContent = historyIsPrivate()
            ? 'Search history is hidden during private or guest listening.'
            : 'No searches yet. Your recent searches will appear here.';
        empty.hidden = entries.length > 0;
        if (count) count.textContent = entries.length + (entries.length === 1 ? ' search' : ' searches');
        entries.forEach(function (query) {
            var item = document.createElement('li');
            var link = document.createElement('a');
            link.href = searchUrl(query);
            link.className = 'it-search-history-link';
            link.setAttribute('aria-label', 'Search again for ' + query);
            var mark = document.createElement('span');
            mark.className = 'it-search-history-mark';
            mark.setAttribute('aria-hidden', 'true');
            var content = document.createElement('span');
            content.className = 'it-search-history-query';
            content.textContent = query;
            var action = document.createElement('span');
            action.className = 'it-search-history-action';
            action.textContent = 'Search again';
            link.appendChild(mark);
            link.appendChild(content);
            link.appendChild(action);
            link.setAttribute('data-nav', 'true');
            item.appendChild(link);
            var remove = document.createElement('button');
            remove.type = 'button';
            remove.className = 'it-search-filter';
            remove.textContent = 'Remove';
            remove.setAttribute('aria-label', 'Remove search for ' + query);
            remove.addEventListener('click', function () {
                try { localStorage.setItem(historyKey, JSON.stringify(readHistory().filter(function (entry) { return entry !== query; }))); }
                catch (_) { window.itAnnounceStatus?.('Could not remove that search on this device.'); return; }
                renderFullHistory();
            });
            item.appendChild(remove);
            list.appendChild(item);
        });
    }

    syncInputWithLocation();
    renderFullHistory();
    window.addEventListener('it:init-page', renderFullHistory);
    window.addEventListener('it-prefs', function () {
        closeHistory();
        historyPanel.replaceChildren();
        if (historyTimer) { clearTimeout(historyTimer); historyTimer = null; }
        lastAutoSaved = null;
        renderFullHistory();
    });
})();
