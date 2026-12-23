"""Part VII regressions in the disposable MVC launch fixture. No production targets."""
import io
import shutil
import wave
from urllib.parse import urlsplit

from playwright.sync_api import sync_playwright

BASE = "http://127.0.0.1:5058"


def visit(page, path):
    result = page.goto(path, wait_until="domcontentloaded")
    if result.status == 429 and path.startswith("/Identity/Account/"):
        # The full launch suite shares a 30-request, one-minute authentication window.
        page.wait_for_timeout(61000)
        result = page.goto(path, wait_until="domcontentloaded")
    assert result.status == 200 and urlsplit(page.url).path.lower() == path.lower(), (path, result.status)


def wait_for(page, condition):
    # Playwright's in-page string predicates require unsafe-eval. Keep the app's CSP enabled.
    for _ in range(100):
        if page.evaluate(condition):
            return
        page.wait_for_timeout(100)
    raise AssertionError(condition)


def passed(*cases):
    print("PASS", *cases, flush=True)


def discover_music(page):
    visit(page, "/")
    sections = page.locator(".ac-home > section").evaluate_all("rows => rows.map(s => s.getAttribute('aria-labelledby'))")
    start = sections.index("shelfTitle")
    assert sections[start:start + 6] == ["shelfTitle", "collegeTitle", "newAlbumsTitle",
                                         "newSinglesTitle", "musicForYouTitle", "playlistsForYouTitle"]
    assert sections.index("genresTitle") > start + 5
    assert "Launch EP" in page.locator('[aria-labelledby="newAlbumsTitle"]').inner_text()
    assert "Launch EP" not in page.locator('[aria-labelledby="newSinglesTitle"]').inner_text()
    latest = page.locator("#shelf .it-shelf-title").all_text_contents()
    assert "Morning Signal" in latest and "Open Window" in latest
    page.locator("#browse").get_by_text("CCIS", exact=True).click()
    wait_for(page, "location.hash === '#browse' && location.search.includes('college=CCIS')")
    results = page.locator("#browse .it-shelf-title").all_text_contents()
    assert "Morning Signal" in results and "Open Window" not in results
    assert page.locator("#shelf .it-shelf-title").all_text_contents() == latest
    page.locator("#browse").get_by_text("All", exact=True).click()
    wait_for(page, "location.hash === '#browse' && !location.search.includes('college=')")
    assert "Open Window" in page.locator("#browse .it-shelf-title").all_text_contents()

    # This launch fixture has two known playable demo tracks and a freshly published EP.
    ids = [int(page.locator(f'#shelf [data-title="{title}"]').get_attribute("data-play"))
           for title in ("Morning Signal", "Open Window")]
    csrf = {"RequestVerificationToken": page.locator('#itPlayer input[name="__RequestVerificationToken"]').input_value()}
    created = page.request.post("/Playlists/Create", form={"Name": "Discover music QA", "IsPublic": "true"}, headers=csrf)
    assert created.ok
    pid = int(urlsplit(created.url).path.split("/")[-1])
    for tid in ids:
        assert page.request.post("/Playlists/AddTrack", form={"playlistId": pid, "trackId": tid}, headers=csrf).ok
    visit(page, "/")
    viewport = page.viewport_size
    for width in (375, 1280):
        page.set_viewport_size({"width": width, "height": 812})
        assert page.locator(".ac-music-row").evaluate_all("""rows => rows.every(row =>
            row.getBoundingClientRect().right <= innerWidth + 1 && row.scrollWidth <= row.clientWidth + 16)""")
    page.set_viewport_size(viewport)
    if page.evaluate("itPlayer.getControls().shuffle"):
        page.evaluate("itPlayer.toggleShuffle()")
    page.locator(f'[data-playlist-id="{pid}"] [data-bulk="play"]').click()
    wait_for(page, f"itPlayer.sourcePlaylist() === '{pid}' && itPlayer.isPlaying()")
    assert page.evaluate("itPlayer.getState().queue.map(t => t.id)") == ids
    page.evaluate("itPlayer.pause()")
    passed("Discover shelf order, college filtering, phone and desktop layout, public playlist playback")


def search(page):
    visit(page, "/")
    field = page.locator("#itSearchInput")
    # Hold a real partial response past the next interaction, even if aborted.
    page.evaluate("""() => {
        const read = window.itRead;
        window.itRead = async (url, options) => {
            const response = await read(url, options);
            if (String(url).includes('q=Slow'))
                await new Promise(resolve => window.releaseSearch = resolve);
            return response;
        };
    }""")
    field.fill("Slow")
    wait_for(page, "!!window.releaseSearch")
    field.fill("")
    page.evaluate("() => { releaseSearch(); window.releaseSearch = null; }")
    page.wait_for_timeout(400)
    assert page.url == BASE + "/" and field.input_value() == ""
    passed("QA-S02")
    field.fill("Slow")
    wait_for(page, "!!window.releaseSearch")
    page.locator("#itLibraryLink").evaluate("a => a.click()")
    page.evaluate("() => { releaseSearch(); window.releaseSearch = null; }")
    wait_for(page, "location.pathname.toLowerCase() === '/library'")
    assert field.input_value() == ""
    passed("QA-S01")
    field.fill("Slow")
    wait_for(page, "!!window.releaseSearch")
    field.fill("Morning")
    wait_for(page, "location.search === '?q=Morning'")
    page.evaluate("releaseSearch()")
    page.wait_for_timeout(400)
    assert field.input_value() == "Morning" and "Morning Signal" in page.locator("#content").inner_text()
    passed("QA-S08", "TC-48")
    field.fill("")
    wait_for(page, "location.pathname === '/'")
    assert field.input_value() == ""
    passed("QA-S07", "TC-47")
    page.evaluate("""() => {
        window.originalAudio = document.querySelector('#audio');
        const listener = document.querySelector('#itPersistentPlayer').dataset.listener;
        localStorage.setItem('it-search-history:' + listener, JSON.stringify(['Morning']));
        document.querySelector('[data-play]').click();
    }""")
    wait_for(page, "itPlayer.isPlaying()")
    field.click()
    page.locator(".it-search-history-item").first.click()
    wait_for(page, "location.search === '?q=Morning'")
    assert page.evaluate("window.originalAudio === document.querySelector('#audio') && itPlayer.isPlaying()")
    passed("QA-S05", "TC-49", "TC-63")


def privacy(page):
    visit(page, "/settings")
    toggle = page.locator('.st-switch[data-key="priv"]')
    assert toggle.get_attribute("aria-checked") == "false"
    page.route("**/settings/save", lambda route: route.fulfill(status=503, body="Unavailable"))
    toggle.evaluate("b => b.click()")
    wait_for(page, "document.querySelector('#stToast').classList.contains('bad')")
    assert toggle.get_attribute("aria-checked") == "false" and not page.evaluate("itPlayer.isPrivate()")
    # A failed regular switch, choice or slider must keep its confirmed state too.
    for key in ("ngig", "nprod", "digest"):
        assert page.locator(f'[data-key="{key}"]').first.evaluate(
            "el => el.disabled || Array.from(el.querySelectorAll('button')).every(b => b.disabled)")
    page.evaluate("""() => {
        const control = key => document.querySelector('[data-key="' + key + '"]');
        const slider = control('txt');
        window.previousSettings = [control('actv').getAttribute('aria-checked'),
            control('dens').querySelector('.on').dataset.value, slider.value, itPrefs.read().txt];
        control('actv').click();
        control('dens').querySelector('.st-chip:not(.on)').click();
        slider.value = slider.value === '125' ? '100' : '125';
        slider.dispatchEvent(new Event('input', {bubbles:true}));
        slider.dispatchEvent(new Event('change', {bubbles:true}));
    }""")
    wait_for(page, "!document.querySelector('.st-shell [aria-busy=true]')")
    assert page.evaluate("""() => {
        const control = key => document.querySelector('[data-key="' + key + '"]');
        const [activity, density, text, stored] = previousSettings;
        return control('actv').getAttribute('aria-checked') === activity &&
            control('dens').querySelector('.on').dataset.value === density &&
            control('txt').value === text && itPrefs.read().txt === stored;
    }""")
    passed("Settings rollback", "Unavailable notification controls")
    page.unroute("**/settings/save")
    passed("QA-P02")

    other = page.context.new_page()
    visit(other, "/search/history")
    page.evaluate("document.querySelector('#itSearchInput').focus()")
    assert page.locator(".it-search-history-item").count() and other.locator(".it-search-history-link").count()
    toggle.evaluate("b => b.click()")
    wait_for(page, "itPlayer.isPrivate()")
    assert toggle.get_attribute("aria-checked") == "true"
    assert page.locator("#itSearchHistory").is_hidden() and page.locator(".it-search-history-item").count() == 0
    passed("QA-P01", "QA-S03")
    wait_for(other, "itPlayer.isPrivate() && !document.querySelector('.it-search-history-link')")
    other.close()
    passed("QA-S04", "TC-138")
    page.locator("#itSearchInput").fill("Secret")
    wait_for(page, "location.search === '?q=Secret'")
    page.wait_for_timeout(1650)
    assert page.evaluate("""() => !localStorage.getItem('it-search-history:' +
                           document.querySelector('#itPersistentPlayer').dataset.listener).includes('Secret')""")
    passed("QA-S06", "TC-51")

    blocked = page.context.new_page()
    blocked.add_init_script("""for (const key of ['localStorage', 'sessionStorage'])
        Object.defineProperty(window, key, {get() { throw new DOMException('Blocked','SecurityError'); }});""")
    visit(blocked, "/settings")
    wait_for(blocked, "window.itPrefs && itPrefs.read().priv === '1'")
    assert blocked.evaluate("itPlayer.isPrivate()")
    blocked.reload(wait_until="domcontentloaded")
    assert blocked.evaluate("itPlayer.isPrivate() && itPrefs.read().priv === '1'")
    blocked.close()
    passed("QA-P03", "TC-136")
    visit(page, "/settings")
    page.evaluate("itTheme.set('light')")
    assert page.evaluate("itTheme.read()") == "light"
    page.once("dialog", lambda dialog: dialog.accept())
    with page.expect_navigation(wait_until="domcontentloaded"):
        page.locator('form[action$="/reset"] button').first.evaluate("b => b.click()")
    assert page.evaluate("itTheme.read() === 'dark' && document.documentElement.dataset.bsTheme === 'dark'")
    assert not page.evaluate("itPlayer.isPrivate()")
    assert page.locator('[data-key="theme"] .st-chip.on').get_attribute("data-value") == "0"
    passed("QA-P04", "TC-137")


def unavailable_mail(page):
    # The isolated launch app has no SMTP configuration.
    visit(page, "/Identity/Account/Manage/Email")
    page.locator("#Input_NewEmail").fill("test-change@example.invalid")
    page.locator("#change-email-button").click()
    page.locator(".alert-danger").wait_for(state="visible")
    assert "Error sending" in page.locator(".alert-danger").inner_text()
    assert page.locator("#Email").input_value() != "test-change@example.invalid"
    passed("Failed email change preserves the current address")


def library(page):
    visit(page, "/library")
    form = page.locator('#newPlaylistDialog form')
    page.evaluate("document.querySelector('#newPlaylistDialog').showModal()")
    field = page.locator("#newPlaylistName")
    assert field.get_attribute("maxlength") == "100"
    field.fill(" " * 3)
    assert form.locator('button[type=submit]').is_disabled()
    field.fill("A" * 100)
    page.route("**/library/createplaylist", lambda r: r.fulfill(status=500, body="test failure"))
    form.locator('button[type=submit]').click()
    page.locator("#sigRecovery").wait_for(state="visible")
    assert page.locator("#newPlaylistDialog").is_hidden() and field.input_value() == "A" * 100
    page.unroute("**/library/createplaylist")
    passed("QA-V01")
    page.evaluate("document.querySelector('#newPlaylistDialog').showModal()")
    form.locator('button[type=submit]').click()
    wait_for(page, "location.pathname.toLowerCase().includes('/playlists/details/')")
    assert "A" * 100 in page.locator("h1").first.inner_text()
    passed("TC-99")


def themes(page):
    for form in ("Login", "Register"):
        path = "/Identity/Account/" + form
        visit(page, path)
        email = page.locator('input[name="Input.Email"]')
        email.fill("visitor@example.invalid")
        assert page.evaluate("""() => {
            const root = document.documentElement;
            const toggle = document.querySelector('#themeToggle');
            const initial = root.dataset.bsTheme;
            for (let i = 0; i < 20; i++) {
                const previous = root.dataset.bsTheme;
                toggle.click();
                if (previous === root.dataset.bsTheme) return false;
            }
            return root.dataset.bsTheme === initial && document.styleSheets.length > 0;
        }""")
        assert email.input_value() == "visitor@example.invalid" and page.url == BASE + path
    passed("TC-301")


def conflict(page):
    visit(page, "/Mixes")
    name = page.locator("#Rule_Name")
    save = page.locator("[data-save-mix]")
    name.fill("Original mix")
    save.evaluate("b => b.click()")
    wait_for(page, "document.querySelector('#Rule_Id')?.value > 0")
    other = page.context.new_page()
    visit(other, urlsplit(page.url).path)
    old = page.locator("#Rule_Revision").input_value()
    name.fill("Updated mix")
    save.evaluate("b => b.click()")
    wait_for(page, f"document.querySelector('#Rule_Revision')?.value !== '{old}'")
    draft = other.locator("#Rule_Name")
    draft.fill("Unsaved changes")
    other.locator("[data-save-mix]").evaluate("b => b.click()")
    other.locator("#mixConflict").wait_for(state="visible")
    assert draft.input_value() == "Unsaved changes"
    other.locator("#mixConflict a").evaluate("a => a.click()")
    wait_for(other, "document.querySelector('#Rule_Name')?.value === 'Updated mix'")
    other.close()
    passed("TC-147")


def playback(page):
    visit(page, "/Tracks")
    page.locator('[data-play][data-title="Morning Signal"]').first.evaluate("b => b.click()")
    wait_for(page, "itPlayer.isPlaying() && itPlayer.getPlaybackPosition().duration > 0")
    toggle = page.locator('#sigDock [data-action="toggle"]')
    toggle.evaluate("b => b.click()")
    wait_for(page, "!itPlayer.isPlaying()")
    page.evaluate("""() => {
        for (const [id, value] of [['itVolume', 0.42], ['itSeek', 50]]) {
            const slider = document.getElementById(id);
            slider.value = value;
            slider.dispatchEvent(new Event('input', {bubbles: true}));
        }
    }""")
    pos = page.evaluate("itPlayer.getPlaybackPosition()")
    assert abs(pos["seconds"] - pos["duration"] / 2) < 0.1
    page.locator('[data-expand-player]').first.evaluate("b => b.click()")
    wait_for(page, "document.querySelector('#itExpanded').open")
    mute = page.locator("#itMute")
    mute.evaluate("b => b.click()")
    assert page.evaluate("itPlayer.getControls().muted")
    mute.evaluate("b => b.click()")
    assert page.evaluate("!itPlayer.getControls().muted && itPlayer.getControls().volume === 0.42")
    passed("TC-55")
    page.locator('#itSpeed').evaluate("s => {s.value = '1.5'; s.dispatchEvent(new Event('change'));}")
    page.keyboard.press("Escape")
    wait_for(page, "!document.querySelector('#itExpanded').open")
    assert page.locator("#sigDock").is_visible()
    passed("TC-65")
    page.reload(wait_until="domcontentloaded")
    wait_for(page, "itPlayer.getPlaybackPosition().playbackRate === 1.5")
    assert not page.evaluate("itPlayer.isPlaying()")
    toggle.evaluate("b => b.click()")
    wait_for(page, "itPlayer.isPlaying() && itPlayer.getPlaybackPosition().seconds > 0")
    resumed = page.evaluate("itPlayer.getPlaybackPosition()")
    assert resumed["trackId"] == pos["trackId"] and abs(resumed["seconds"] - pos["seconds"]) < 0.8
    assert resumed["playbackRate"] == 1.5
    passed("TC-56", "TC-61")
    page.locator('#sigDock [data-action="next"]').evaluate("b => b.click()")
    wait_for(page, f"itPlayer.isPlaying() && itPlayer.getPlaybackPosition().trackId !== {pos['trackId']}")
    passed("TC-06")
    toggle.evaluate("b => b.click()")


def guest(page):
    visit(page, "/Home/Privacy")
    field = page.locator("#itSearchInput")
    field.fill("a")
    page.wait_for_timeout(400)
    assert urlsplit(page.url).path.lower() == "/home/privacy"
    passed("QA-G01")
    field.fill("Morning")
    field.fill("")
    page.wait_for_timeout(400)
    assert urlsplit(page.url).path.lower() == "/home/privacy"
    passed("QA-G03")


def device(page):
    visit(page, "/device/index.html")
    data = io.BytesIO()
    with wave.open(data, "wb") as audio:
        audio.setparams((1, 2, 8000, 0, "NONE", "not compressed"))
        audio.writeframes(bytes(160000))
    file = {"name": "local.wav", "mimeType": "audio/wav", "buffer": data.getvalue()}
    files = page.locator("#files")
    songs = page.locator("#queue button")
    files.set_input_files(file)
    assert songs.count() == 1
    page.locator("#clear").click()
    assert songs.count() == 0
    passed("QA-D01", "TC-151")
    files.set_input_files(file)
    songs.first.click()
    wait_for(page, "document.querySelector('audio').currentTime > 0")
    page.locator("#remove").click()
    assert page.evaluate("""() => {
        const a = document.querySelector('audio');
        return !a.paused && a.src.startsWith('blob:') && document.querySelector('#title').textContent === 'local.wav';
    }""")
    passed("QA-D03", "TC-150")
    # Exercise persisted page events even on headless browsers without a back/forward cache.
    page.evaluate("""() => {
        dispatchEvent(new PageTransitionEvent('pagehide', {persisted:true}));
        dispatchEvent(new PageTransitionEvent('pageshow', {persisted:true}));
    }""")
    assert songs.count() == 0 and page.evaluate("!document.querySelector('audio').getAttribute('src')")
    visit(page, "/library")
    page.go_back(wait_until="domcontentloaded")
    assert page.locator("#queue button").count() == 0
    passed("QA-D02")


def lyrics(page):
    visit(page, "/Tracks")
    page.evaluate("""() => {
        const read = window.itRead;
        const buttons = [...document.querySelectorAll('[data-play]')];
        window.trackIds = [...new Set(buttons.map(b => Number(b.dataset.play)))];
        window.itRead = (url, options) => {
            if (!String(url).includes('/playback/lyrics/')) return read(url, options);
            const index = trackIds.indexOf(Number(String(url).split('/').pop()));
            return Promise.resolve(Response.json({data: {
                instrumentalId: index < 2 ? trackIds[3] : null,
                lines: [{text:'Test line', milliseconds:index === 0 ? 0 : null}]
            }}));
        };
        itPlayer.resumeQueue(trackIds.map(id => ({id, title:'Test'})), trackIds[0], 0, false, 'Test');
        document.querySelector('[data-expand-player]').click();
        document.querySelector('#acLyricsToggle').click();
    }""")
    button = page.locator("#itLyrics [data-backing]")
    page.locator("#itLyrics .it-lines button").first.wait_for()
    assert button.is_visible()
    passed("QA-L01")
    page.evaluate("itPlayer.next()")
    page.locator("#itLyrics .it-lines p").first.wait_for()
    assert button.is_visible() and page.locator("#itLyrics [data-sing]").is_hidden()
    button.click()
    assert page.evaluate("itPlayer.backing() === trackIds[3]")
    passed("QA-L02")
    page.evaluate("itPlayer.next()")
    wait_for(page, "itPlayer.getCurrentTrack().id === trackIds[2] && document.querySelector('#itLyrics .it-lines p') !== null")
    assert button.is_hidden()
    passed("QA-L03")


def offline(page):
    visit(page, "/Tracks")
    # Stub only the permission service, never store or export a recording.
    page.evaluate("""() => {
        window.saveAttempts = 0;
        itOffline.permission = async () => true;
        itOffline.save = async () => window.saveAttempts++;
        const id = Number(document.querySelector('[data-play]').dataset.play);
        itPlayer.resumeQueue([{id, title:'Test'}], id, 0, false, 'Test');
        document.querySelector('[data-expand-player]').click();
    }""")
    wait_for(page, "document.querySelector('#itOfflineSave')?.hidden === false")
    passed("QA-O01")
    page.evaluate("""() => {
        itOffline.permission = () => new Promise(resolve => window.grant = resolve);
        dispatchEvent(new Event('it-prefs'));
    }""")
    wait_for(page, "!!window.grant")
    page.evaluate("""async () => { itPrefs.set('priv','1'); grant(true); await Promise.resolve(); }""")
    assert page.locator("#itOfflineSave").is_hidden()
    passed("QA-O02")
    page.evaluate("document.querySelector('#itOfflineSave').click()")
    assert page.evaluate("window.saveAttempts") == 0
    passed("QA-O03")
    page.evaluate("itPrefs.set('priv','0')")


def header(page):
    visit(page, "/Tracks")
    toggle = page.locator("#itFeaturesToggle")
    toggle.focus()
    page.keyboard.press("Enter")
    wait_for(page, "document.querySelector('#itFeatureDrawer').open")
    for key in ("Shift+Tab", "Tab"):
        page.keyboard.press(key)
        assert page.evaluate("document.querySelector('#itFeatureDrawer').contains(document.activeElement)")
    page.keyboard.press("Escape")
    wait_for(page, "document.activeElement.id === 'itFeaturesToggle'")
    passed("TC-302")

    # Supply an unread count even when the disposable listener's inbox is empty.
    viewport = page.viewport_size
    for width in (320, 375, 414):
        page.set_viewport_size({"width": width, "height": 812})
        page.evaluate("""() => {
            document.documentElement.style.setProperty('font-size', '200%', 'important');
            const badge = document.querySelector('#itNotificationBell .it-notification-badge');
            badge.textContent = '12';
            badge.hidden = false;
        }""")
        page.wait_for_timeout(250)
        box = page.locator("#itNotificationBell .it-notification-badge").bounding_box()
        assert box and box["x"] >= 0 and box["y"] >= 0
        assert box["x"] + box["width"] <= width and box["y"] + box["height"] <= 812
    page.set_viewport_size(viewport)
    passed("TC-303")

    visit(page, "/Tracks")
    page.locator('[data-play][data-title="Morning Signal"]').first.evaluate("b => b.click()")
    wait_for(page, "itPlayer.isPlaying()")
    page.evaluate("window.scrollTo(0, document.body.scrollHeight)")
    page.wait_for_timeout(200)
    assert page.evaluate("""() => ['.it-header-persistent', '#sigDock [data-action=toggle]'].every(selector => {
        const box = document.querySelector(selector).getBoundingClientRect();
        return box.width > 0 && box.height > 0 && box.top >= -1 && box.bottom <= innerHeight + 1;
    })""")
    passed("TC-300")
    page.evaluate("""() => {
        window.startAudio = document.querySelector('#audio');
        for (const path of ['/settings', '/library', '/dedications', '/Tracks', '/library'])
            itNavigate(path, {method:'GET'}, true);
    }""")
    wait_for(page, "location.pathname.toLowerCase()==='/library' && !!document.querySelector('#newPlaylistDialog')")
    assert page.evaluate("""() => window.startAudio === document.querySelector('#audio') &&
        [...document.querySelectorAll('link[rel=stylesheet]')].some(link =>
            link.href.includes('library.css') && link.sheet && !link.disabled)""")
    passed("TC-304")


def check_browser(cookies, checks=None):
    with sync_playwright() as driver:
        browser = driver.chromium.launch(executable_path=shutil.which("google-chrome") or shutil.which("chromium"),
                                         args=["--autoplay-policy=no-user-gesture-required"])
        context = browser.new_context(base_url=BASE, service_workers="block")
        context.set_default_timeout(10000)
        context.route("**/*", lambda route: route.continue_() if route.request.url.startswith(BASE + "/")
                      else route.abort())
        errors = []
        context.on("page", lambda page: page.on("pageerror", lambda err: errors.append(str(err))))
        page = context.new_page()
        if not checks or "guest" in checks:
            guest(page)
        if not checks or "themes" in checks:
            themes(page)
        context.add_cookies(cookies)
        for check in (search, privacy, library, conflict, playback, device, lyrics, offline, header, discover_music, unavailable_mail):
            if not checks or check.__name__ in checks:
                check(page)
        assert not errors, errors
        browser.close()
