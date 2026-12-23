"""TC-75. Send Linux desktop commands to Chrome, without invoking JS media handlers."""
import json
import os
import re
import shutil
import subprocess
import sys
import time

from playwright.sync_api import sync_playwright

from part_vii_browser import BASE, visit, wait_for

PLAYER = "org.mpris.MediaPlayer2.Player"


def call(destination, path, method, *args):
    return subprocess.check_output(
        ["dbus-send", "--session", "--print-reply", "--dest=" + destination,
         path, method, *args], text=True, timeout=5)


def wait_until(read, description, seconds=5):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        value = read()
        if value:
            return value
        time.sleep(0.08)
    raise AssertionError("Timed out waiting for " + description)


def desktop_player():
    names = call("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus.ListNames")
    players = re.findall(r'string "(org\.mpris\.MediaPlayer2\.[^"]+)"', names)
    assert len(players) <= 1, "Expected an isolated media session"
    return players[0] if players else None


def exercise(page):
    visit(page, "/Tracks")
    tracks = page.request.get(BASE + "/Tracks?queue=true").json()["data"]["tracks"]
    first, second = [next(t for t in tracks if t["title"] == title)
                     for title in ("Morning Signal", "Paper Satellites")]
    # Playwright's context.new_page() can create a separate visible window.
    # Open a real sibling tab, then check that switching tabs hides the player.
    with page.expect_popup(timeout=5000) as opened:
        page.evaluate("() => { window.open('about:blank', '_blank'); }")
    other = opened.value
    # Let Chrome use actual tab focus instead of the automation driver's forced focus.
    sessions = [page.context.new_cdp_session(tab) for tab in (page, other)]
    for session in sessions:
        session.send("Emulation.setFocusEmulationEnabled", {"enabled": False})
    page.bring_to_front()
    wait_for(page, "!document.hidden")
    page.evaluate("q => itPlayer.resumeQueue(q, q[0].id, 0, true, 'TC-75')", [first, second])
    wait_for(page, "itPlayer.isPlaying() && itPlayer.getPlaybackPosition().seconds > 0")
    other.bring_to_front()
    page.wait_for_timeout(250)
    hidden = page.evaluate("document.hidden")
    print("TC-75 background tab hidden:", hidden, flush=True)
    name = wait_until(desktop_player, "Chrome MPRIS registration")
    print("TC-75 Linux desktop service", name, flush=True)

    def command(method, *args):
        return call(name, "/org/mpris/MediaPlayer2", method, *args)

    def metadata():
        return command("org.freedesktop.DBus.Properties.Get", "string:" + PLAYER, "string:Metadata")

    def position():
        return page.evaluate("itPlayer.getPlaybackPosition()")

    wait_until(lambda: first["title"] in metadata(), "first title in desktop controls")
    command(PLAYER + ".Pause")
    wait_for(page, "!itPlayer.isPlaying()")
    paused = position()
    assert paused["trackId"] == first["id"] and paused["seconds"] + 4 < paused["duration"]
    page.wait_for_timeout(300)
    assert abs(position()["seconds"] - paused["seconds"]) < .1
    print("TC-75 desktop Pause held the first track", flush=True)

    command(PLAYER + ".Seek", "int64:2000000")
    wait_until(lambda: abs(position()["seconds"] - paused["seconds"] - 2) < .2, "two-second seek")
    assert position()["trackId"] == first["id"] and not page.evaluate("itPlayer.isPlaying()")
    print("TC-75 desktop Seek advanced two seconds", flush=True)

    command(PLAYER + ".Play")
    wait_for(page, "itPlayer.isPlaying()")
    wait_until(lambda: position()["seconds"] > paused["seconds"] + 2.2, "resumed audio")
    playing = position()
    assert playing["trackId"] == first["id"] and playing["duration"] - playing["seconds"] > 1.5
    print("TC-75 desktop Play resumed the same track", flush=True)

    command(PLAYER + ".Next")
    # The switch must precede natural playback of the next track.
    wait_until(lambda: position()["trackId"] == second["id"], "immediate skip", seconds=1.4)
    wait_for(page, "itPlayer.isPlaying() && itPlayer.getPlaybackPosition().seconds > 0")
    wait_until(lambda: second["title"] in metadata(), "updated desktop title")
    assert position()["trackId"] == second["id"]
    assert hidden and page.evaluate("document.hidden"), "Player tab was not backgrounded"
    print("TC-75 confirmed background playback", flush=True)
    print("PASS TC-75 desktop Next switched audio and metadata in the background", flush=True)


if __name__ == "__main__":
    assert os.environ.get("ISKOLARTUNES_LAUNCH_FIXTURE") == "isolated-docker"
    cookies = json.load(sys.stdin)
    with sync_playwright() as driver:
        browser = driver.chromium.launch(headless=False, executable_path=shutil.which("google-chrome")
                                         or shutil.which("chromium"),
                                         args=["--autoplay-policy=no-user-gesture-required"])
        print("TC-75 Chrome", browser.version, flush=True)
        context = browser.new_context(base_url=BASE, service_workers="block")
        context.route("**/*", lambda route: route.continue_() if route.request.url.startswith(BASE + "/")
                      else route.abort())
        context.add_cookies(cookies)
        page = context.new_page()
        try:
            exercise(page)
        except Exception:
            print("TC-75 diagnostic", page.evaluate("""() => ({
                hidden: document.hidden, playback: navigator.mediaSession?.playbackState,
                position: window.itPlayer?.getPlaybackPosition()
            })"""), flush=True)
            raise
        browser.close()
