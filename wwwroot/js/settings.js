(function register(mount) {
    window.addEventListener('it:init-page', mount);
    if (document.currentScript?.dataset.partialPage !== 'true') mount();
})(function mount() {
    'use strict';
    var root = document.documentElement;
    var shell = document.querySelector('.st-shell');
    if (!shell || shell.dataset.settingsReady) return;
    shell.dataset.settingsReady = 'true';

    var saveUrl = shell.getAttribute('data-save-url');
    var profileUrl = shell.getAttribute('data-profile-url');
    var passwordUrl = shell.getAttribute('data-password-url');
    var deleteUrl = shell.getAttribute('data-delete-url');
    var tokenInput = shell.closest('.st-frame').querySelector('input[name="__RequestVerificationToken"]');
    var toastEl = document.getElementById('stToast');
    var toastTimer = null;
    var CLIENT = ['txt', 'dens', 'rmot', 'hic', 'focus', 'spin', 'lang', 'priv',
        'autoplay', 'rep', 'xfade', 'gapless', 'norm', 'eq', 'eqLow', 'eqMid', 'eqHigh', 'saver', 'mono', 'showpnl', 'keyson', 'announce'];

    // ---- Toast and requests ----
    function toast(message, isError) {
        toastEl.textContent = message;
        toastEl.classList.toggle('bad', !!isError);
        toastEl.classList.add('show');
        clearTimeout(toastTimer);
        toastTimer = setTimeout(function () { toastEl.classList.remove('show'); }, 1800);
    }

    function save(key, value) {
        var body = new FormData();
        body.append('key', key);
        body.append('value', value);
        body.append('__RequestVerificationToken', tokenInput ? tokenInput.value : '');
        return fetch(saveUrl, { method: 'POST', body: body, credentials: 'same-origin', redirect: 'manual' })
            .then(function (r) {
                if (window.itCheckSessionExpired(r)) return false;
                if (!r.ok) throw new Error('save failed');
                toast('Saved');
                return true;
            })
            .catch(function () { toast('Could not save. Please try again.', true); return false; });
    }

    function postJson(url, payload) {
        return fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            redirect: 'manual',
            headers: {
                'Content-Type': 'application/json',
                'RequestVerificationToken': tokenInput ? tokenInput.value : ''
            },
            body: JSON.stringify(payload)
        }).then(function (r) {
            if (window.itCheckSessionExpired(r)) return { ok: false, body: {}, expired: true };
            return r.json().catch(function () { return {}; }).then(function (body) {
                return { ok: r.ok, body: body };
            });
        });
    }

    function clearErrors() {
        shell.querySelectorAll('.st-err').forEach(function (e) { e.textContent = ''; });
    }

    function showErrors(list, rows) {
        var general = false;
        var first = null;
        list.forEach(function (er) {
            var target = null;
            var m = /^Links\[(\d+)\]\./.exec(er.field);
            if (m && rows && rows[Number(m[1])]) {
                target = rows[Number(m[1])].querySelector('.st-err');
            } else {
                target = shell.querySelector('.st-err[data-err="' + er.field + '"]');
            }
            if (target) {
                target.textContent = target.textContent ? target.textContent + ' ' + er.message : er.message;
                if (!first) first = target;
            } else {
                general = true;
            }
        });
        toast(general ? 'Please check your entries.' : 'Fix the highlighted fields.', true);
        if (first) first.scrollIntoView({ block: 'center', behavior: 'smooth' });
    }

    // ---- Applying settings ----
    function change(key, value) {
        if (key === 'theme') {
            window.itTheme.set(value === '1' ? 'light' : 'dark');
        } else if (window.itPrefs && CLIENT.indexOf(key) !== -1) {
            window.itPrefs.set(key, value);
        }
        save(key, value);
    }

    function selectChip(group, chip) {
        group.querySelectorAll('.st-chip').forEach(function (c) {
            var is = c === chip;
            c.classList.toggle('on', is);
            c.setAttribute('aria-checked', is ? 'true' : 'false');
        });
    }

    shell.addEventListener('click', function (e) {
        var sw = e.target.closest('.st-switch');
        if (sw && !sw.disabled) {
            var on = sw.getAttribute('aria-checked') !== 'true';
            if (sw.dataset.key === 'priv') {
                // Never clear a private queue or claim a change before the server accepts it.
                sw.disabled = true;
                sw.setAttribute('aria-busy', 'true');
                save('priv', on ? '1' : '0').then(function (ok) {
                    if (ok) {
                        sw.setAttribute('aria-checked', String(on));
                        window.itPrefs.set('priv', on ? '1' : '0');
                    }
                }).finally(function () {
                    sw.disabled = false;
                    sw.removeAttribute('aria-busy');
                });
                return;
            }
            sw.setAttribute('aria-checked', on ? 'true' : 'false');
            change(sw.getAttribute('data-key'), on ? '1' : '0');
            return;
        }
        var chip = e.target.closest('.st-chip');
        if (chip && !chip.disabled) {
            var group = chip.parentElement;
            selectChip(group, chip);
            change(group.getAttribute('data-key'), chip.getAttribute('data-value'));
        }
    });

    shell.addEventListener('input', function (e) {
        var r = e.target;
        if (!r.classList || !r.classList.contains('st-range')) return;
        r.nextElementSibling.textContent = r.value + (r.getAttribute('data-unit') || '');
    });

    shell.addEventListener('change', function (e) {
        var r = e.target;
        if (!r.classList || !r.classList.contains('st-range')) return;
        var key = r.getAttribute('data-key');
        if (window.itPrefs && CLIENT.indexOf(key) !== -1) window.itPrefs.set(key, r.value);
        save(key, r.value);
    });

    document.getElementById('itResetEq')?.addEventListener('click', () => {
        shell.querySelectorAll('.st-range[data-key^="eq"]').forEach(slider => {
            slider.value = '0';
            slider.dispatchEvent(new Event('input', { bubbles: true }));
            slider.dispatchEvent(new Event('change', { bubbles: true }));
        });
    });

    // Ask before dangerous actions (forms marked with data-confirm)
    shell.addEventListener('submit', function (e) {
        var msg = e.target.getAttribute && e.target.getAttribute('data-confirm');
        if (msg && !window.confirm(msg)) e.preventDefault();
    });

    // ---- Apply saved values when the page opens ----
    var themeGroup = shell.querySelector('.st-chips[data-key="theme"]');
    if (themeGroup) {
        function syncTheme() {
            var current = root.dataset.bsTheme === 'light' ? '1' : '0';
            selectChip(themeGroup, themeGroup.querySelector('.st-chip[data-value="' + current + '"]'));
        }
        syncTheme();
        window.addEventListener('it:theme-changed', syncTheme);
        window.addEventListener('it:before-swap', function () {
            window.removeEventListener('it:theme-changed', syncTheme);
        }, { once: true });
    }

    function domValue(key) {
        var el = shell.querySelector('[data-key="' + key + '"]');
        if (!el) return null;
        if (el.classList.contains('st-switch')) return el.getAttribute('aria-checked') === 'true' ? '1' : '0';
        if (el.classList.contains('st-range')) return el.value;
        var on = el.querySelector('.st-chip.on');
        return on ? on.getAttribute('data-value') : null;
    }

    if (window.itPrefs) {
        var initial = {};
        CLIENT.forEach(function (k) {
            var v = domValue(k);
            if (v !== null) initial[k] = v;
        });
        window.itPrefs.merge(initial);
        var privacy = shell.querySelector('[data-key="priv"]');
        if (privacy) {
            function syncPrivacy() {
                privacy.setAttribute('aria-checked', String(window.itPrefs.read().priv === '1'));
            }
            window.addEventListener('it-prefs', syncPrivacy);
            window.addEventListener('it:before-swap', function () {
                window.removeEventListener('it-prefs', syncPrivacy);
            }, { once: true });
        }
    }

    // ---- Section nav ----
    var sections = Array.prototype.slice.call(shell.querySelectorAll('.st-section'));
    var navItems = Array.prototype.slice.call(shell.querySelectorAll('.st-nav-item'));
    var search = document.getElementById('stSearch');
    var empty = document.getElementById('stEmpty');

    function show(slug) {
        if (!sections.some(function (s) { return s.id === slug; })) slug = sections[0].id;
        sections.forEach(function (s) { s.classList.toggle('active', s.id === slug); });
        navItems.forEach(function (n) {
            n.classList.toggle('active', n.getAttribute('data-section') === slug);
        });
        return slug;
    }

    function clearSearch() {
        search.value = '';
        shell.classList.remove('searching');
        empty.hidden = true;
        sections.forEach(function (s) {
            s.classList.remove('hit');
            s.querySelectorAll('.st-row').forEach(function (row) { row.classList.remove('nomatch'); });
        });
    }

    navItems.forEach(function (item) {
        item.addEventListener('click', function (e) {
            e.preventDefault();
            clearSearch();
            var slug = show(item.getAttribute('data-section'));
            history.replaceState(history.state, '', '#' + slug);
            var selected = document.getElementById(slug);
            if (selected) {
                selected.tabIndex = -1;
                selected.focus({ preventScroll: true });
                selected.scrollIntoView({ block: 'start' });
            }
        });
    });

    show(location.hash.replace('#', ''));

    // ---- Search ----
    search.addEventListener('input', function () {
        var q = search.value.trim().toLowerCase();
        shell.classList.toggle('searching', q.length > 0);
        var any = false;
        sections.forEach(function (s) {
            var hit = false;
            s.querySelectorAll('.st-row').forEach(function (row) {
                var match = !q || (row.getAttribute('data-search') || '').indexOf(q) !== -1;
                row.classList.toggle('nomatch', !match);
                if (match) hit = true;
            });
            s.classList.toggle('hit', hit && q.length > 0);
            if (hit && q.length > 0) any = true;
        });
        empty.hidden = q.length === 0 || any;
    });

    // ---- Profile ----
    var linksBox = document.getElementById('stLinks');
    var linkTpl = document.getElementById('stLinkTpl');
    var addBtn = document.getElementById('stAddLink');
    var saveBtn = document.getElementById('stProfileSave');
    var MAX_LINKS = 10;
    var submittedRows = [];

    if (saveBtn && linksBox && linkTpl && addBtn) {
        var lowerFirst = function (s) { return s.charAt(0).toLowerCase() + s.slice(1); };
        var val = function (el) { var v = el.value.trim(); return v === '' ? null : v; };

        var refreshLink = function (row) {
            var sel = row.querySelector('.st-plat');
            var opt = sel.options[sel.selectedIndex];
            row.querySelector('.st-value').placeholder = opt ? opt.getAttribute('data-ph') : '';
            row.querySelector('.st-label').hidden = sel.value !== 'Other';
        };

        var updateAdd = function () {
            addBtn.disabled = linksBox.children.length >= MAX_LINKS;
        };

        Array.prototype.forEach.call(linksBox.children, refreshLink);
        updateAdd();

        addBtn.addEventListener('click', function () {
            if (linksBox.children.length >= MAX_LINKS) return;
            linksBox.appendChild(linkTpl.content.cloneNode(true));
            refreshLink(linksBox.lastElementChild);
            updateAdd();
            linksBox.lastElementChild.querySelector('.st-value').focus();
        });

        shell.addEventListener('click', function (e) {
            var vbtn = e.target.closest('.st-vbtn');
            if (vbtn) {
                vbtn.parentElement.querySelectorAll('.st-vbtn').forEach(function (b) {
                    b.classList.toggle('on', b === vbtn);
                });
                return;
            }
            var x = e.target.closest('.st-x');
            if (x) {
                x.closest('.st-link').remove();
                updateAdd();
            }
        });

        shell.addEventListener('change', function (e) {
            if (e.target.classList && e.target.classList.contains('st-plat')) {
                refreshLink(e.target.closest('.st-link'));
            }
        });

        var collect = function () {
            var data = {};
            shell.querySelectorAll('[data-pf]').forEach(function (el) {
                data[lowerFirst(el.getAttribute('data-pf'))] = val(el);
            });

            data.publicFields = [];
            shell.querySelectorAll('.st-vis[data-field]').forEach(function (g) {
                var on = g.querySelector('.st-vbtn.on');
                if (on && on.getAttribute('data-vis') === 'public') data.publicFields.push(g.getAttribute('data-field'));
            });

            data.links = [];
            submittedRows = [];
            linksBox.querySelectorAll('.st-link').forEach(function (row) {
                var value = row.querySelector('.st-value').value.trim();
                if (!value) return; // blank rows are ignored
                var on = row.querySelector('.st-vbtn.on');
                submittedRows.push(row);
                data.links.push({
                    platform: row.querySelector('.st-plat').value,
                    label: val(row.querySelector('.st-label')),
                    value: value,
                    isPublic: !!on && on.getAttribute('data-vis') === 'public'
                });
            });
            return data;
        };

        saveBtn.addEventListener('click', function () {
            clearErrors();
            var payload = collect();
            saveBtn.disabled = true;

            postJson(profileUrl, payload)
                .then(function (res) {
                    if (res.ok) toast('Profile saved');
                    else if (res.expired) return;
                    else if (res.body && res.body.errors) showErrors(res.body.errors, submittedRows);
                    else toast('Could not save. Please try again.', true);
                })
                .catch(function () { toast('Could not save. Please try again.', true); })
                .then(function () { saveBtn.disabled = false; });
        });
    }

    // ---- Change password ----
    var pwBtn = document.getElementById('stPwSave');
    if (pwBtn) {
        pwBtn.addEventListener('click', function () {
            clearErrors();
            var cur = document.getElementById('stPwCur');
            var n1 = document.getElementById('stPwNew');
            var n2 = document.getElementById('stPwNew2');
            pwBtn.disabled = true;

            postJson(passwordUrl, {
                currentPassword: cur ? cur.value : null,
                newPassword: n1.value,
                confirmPassword: n2.value
            })
                .then(function (res) {
                    if (res.ok) {
                        toast('Password updated');
                        if (cur) cur.value = '';
                        n1.value = '';
                        n2.value = '';
                    } else if (res.expired) {
                        return;
                    } else if (res.body && res.body.errors) {
                        showErrors(res.body.errors);
                    } else {
                        toast('Could not update the password.', true);
                    }
                })
                .catch(function () { toast('Could not update the password.', true); })
                .then(function () { pwBtn.disabled = false; });
        });
    }

    // ---- Delete account ----
    var delToggle = document.getElementById('stDeleteToggle');
    var delBox = document.getElementById('stDeleteBox');
    var delGo = document.getElementById('stDeleteGo');
    var delInput = document.getElementById('stDeleteConfirm');

    if (delToggle && delBox && delGo && delInput) {
        delToggle.addEventListener('click', function () {
            delBox.hidden = !delBox.hidden;
            if (!delBox.hidden) delInput.focus();
        });

        delGo.addEventListener('click', function () {
            clearErrors();
            delGo.disabled = true;
            postJson(deleteUrl, { confirm: delInput.value })
                .then(function (res) {
                    if (res.ok) {
                        window.itOffline?.lock();
                        window.location.href = (res.body && res.body.redirect) || '/';
                    } else if (res.expired) {
                        return;
                    } else if (res.body && res.body.errors) {
                        showErrors(res.body.errors);
                    } else {
                        toast('Could not delete the account.', true);
                    }
                })
                .catch(function () { toast('Could not delete the account.', true); })
                .then(function () { delGo.disabled = false; });
        });
    }
});
