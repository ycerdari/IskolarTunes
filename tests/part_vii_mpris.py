"""TC-75. Send Linux desktop commands to Chrome, without invoking JS media handlers."""
import json
import os
import re
import shutil
import socket
import subprocess
import sys
import time
from contextlib import contextmanager
from http.client import HTTPConnection

from part_vii_browser import BASE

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


@contextmanager
def chrome(cookies):
    # Use ChromeDriver for this test only. Playwright forces both tabs to
    # retain focus, which prevents the OS test from proving background state.
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = sock.getsockname()[1]
    path = shutil.which("chromedriver") or os.path.join(os.environ["CHROMEWEBDRIVER"], "chromedriver")
    driver = subprocess.Popen([path, "--port=" + str(port)])
    prefix = ""

    def request(method, uri, data=None):
        connection = HTTPConnection("127.0.0.1", port, timeout=15)
        try:
            connection.request(method, prefix + uri, json.dumps(data) if data is not None else None,
                               {"Content-Type": "application/json"})
            response = connection.getresponse()
            result = json.load(response)["value"]
            if response.status != 200:
                raise RuntimeError(f"ChromeDriver {uri}: {result.get('error')}")
            return result
        finally:
            connection.close()

    def ready():
        if driver.poll() is not None:
            raise RuntimeError("ChromeDriver stopped")
        try:
            return request("GET", "/status")["ready"]
        except ConnectionRefusedError:
            return False

    def script(code, *args):
        return request("POST", "/execute/sync", {"script": code, "args": args})

    try:
        wait_until(ready, "ChromeDriver startup")
        session = request("POST", "/session", {"capabilities": {"alwaysMatch": {
            "browserName": "chrome", "goog:chromeOptions": {"args": [
                "--autoplay-policy=no-user-gesture-required", "--disable-dev-shm-usage",
                "--no-first-run", "--disable-background-networking"
            ]}}}})
        prefix = "/session/" + session["sessionId"]
        print("TC-75 Chrome", session["capabilities"]["browserVersion"], flush=True)
        request("POST", "/url", {"url": BASE + "/"})
        assert script("return location.origin") == BASE
        for item in cookies:
            assert item["url"] == BASE
            request("POST", "/cookie", {"cookie": {"name": item["name"], "value": item["value"], "path": "/"}})
        request("POST", "/url", {"url": BASE + "/Tracks"})
        assert script("return location.origin + location.pathname").lower() == (BASE + "/Tracks").lower()
        yield script
    finally:
        try:
            if prefix:
                request("DELETE", "")
        finally:
            driver.terminate()
            driver.wait(timeout=5)


def exercise(js):
    first, second = js("""
        return fetch('/Tracks?queue=true').then(r => r.json()).then(r => {
            const q = ['Morning Signal', 'Paper Satellites'].map(title =>
                r.data.tracks.find(t => t.title === title));
            itPlayer.resumeQueue(q, q[0].id, 0, true, 'TC-75');
            return q;
        });
    """)

    def position():
        return js("return itPlayer.getPlaybackPosition()")

    def playing():
        return js("return itPlayer.isPlaying()")

    wait_until(lambda: playing() and position()["seconds"] > 0, "first recording")
    # Leave WebDriver attached to the player, and put a blank tab in front.
    js("window.open('about:blank', '_blank');")
    time.sleep(.25)
    hidden = js("return document.hidden")
    print("TC-75 background tab hidden:", hidden, flush=True)
    name = wait_until(desktop_player, "Chrome MPRIS registration")
    print("TC-75 Linux desktop service", name, flush=True)

    def command(method, *args):
        return call(name, "/org/mpris/MediaPlayer2", method, *args)

    def metadata():
        return command("org.freedesktop.DBus.Properties.Get", "string:" + PLAYER, "string:Metadata")

    wait_until(lambda: first["title"] in metadata(), "first title in desktop controls")
    command(PLAYER + ".Pause")
    wait_until(lambda: not playing(), "paused state")
    paused = position()
    assert paused["trackId"] == first["id"] and paused["seconds"] + 4 < paused["duration"]
    time.sleep(.3)
    assert abs(position()["seconds"] - paused["seconds"]) < .1
    print("TC-75 desktop Pause held the first track", flush=True)

    # Seek may be delivered by Chrome as a fixed-size forward action. A
    # desktop scrub uses SetPosition with the active track's MPRIS path.
    track = re.search(r'object path "([^"]+)"', metadata())
    assert track, "No MPRIS track path"
    target = round((paused["seconds"] + 2) * 1_000_000)
    command(PLAYER + ".SetPosition", "objpath:" + track[1], f"int64:{target}")
    wait_until(lambda: abs(position()["seconds"] - paused["seconds"] - 2) < .2, "two-second seek")
    assert position()["trackId"] == first["id"] and not playing()
    print("TC-75 desktop Seek advanced two seconds via SetPosition", flush=True)

    # Also exercise relative controls. A ten-second default would overshoot this clip.
    for delta in (-2, 2):
        before = position()["seconds"]
        command(PLAYER + ".Seek", f"int64:{delta * 1_000_000}")
        wait_until(lambda: abs(position()["seconds"] - before - delta) < .2,
                   f"relative seek by {delta} seconds")
        assert position()["trackId"] == first["id"] and not playing()
        print("TC-75 desktop relative Seek", delta, "seconds", flush=True)

    command(PLAYER + ".Play")
    wait_until(playing, "playing state")
    wait_until(lambda: position()["seconds"] > paused["seconds"] + 2.2, "resumed audio")
    resumed = position()
    assert resumed["trackId"] == first["id"] and resumed["duration"] - resumed["seconds"] > 1.5
    print("TC-75 desktop Play resumed the same track", flush=True)

    command(PLAYER + ".Next")
    # The switch must precede natural playback of the next track.
    wait_until(lambda: position()["trackId"] == second["id"], "immediate skip", seconds=1.4)
    wait_until(lambda: playing() and position()["seconds"] > 0, "second recording")
    wait_until(lambda: second["title"] in metadata(), "updated desktop title")
    assert position()["trackId"] == second["id"]
    assert hidden and js("return document.hidden"), "Player tab was not backgrounded"
    print("TC-75 confirmed background playback", flush=True)
    print("PASS TC-75 desktop Next switched audio and metadata in the background", flush=True)


if __name__ == "__main__":
    assert os.environ.get("ISKOLARTUNES_LAUNCH_FIXTURE") == "isolated-docker"
    cookies = json.load(sys.stdin)
    with chrome(cookies) as script:
        try:
            exercise(script)
        except Exception:
            print("TC-75 diagnostic", script("""
                return {hidden: document.hidden, playback: navigator.mediaSession?.playbackState,
                        position: window.itPlayer?.getPlaybackPosition()};
            """), flush=True)
            raise
