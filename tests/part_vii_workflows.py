"""Additional Part VII checks. Only the launch suite's disposable local accounts are used."""
import html
import json
import re
import secrets
import urllib.error
import urllib.parse
import urllib.request
from datetime import date, timedelta

BASE = "http://127.0.0.1:5058"


class Fixture:
    def __init__(self, client, form):
        self.client = client
        self.token = form(self.get("/Together")).token
        assert self.token

    def send(self, path, payload=None, kind="application/x-www-form-urlencoded", expected=200):
        assert path.startswith("/") and not path.startswith("//")
        headers = {"RequestVerificationToken": self.token, "Content-Type": kind} if payload is not None else {}
        try:
            result = self.client.open(urllib.request.Request(BASE + path, data=payload, headers=headers), timeout=30)
        except urllib.error.HTTPError as error:
            result = error
        with result:
            assert result.url.startswith(BASE + "/")
            assert result.status == expected, (path, result.status, expected)
            return result.read().decode()

    def get(self, path, expected=200):
        return self.send(path, expected=expected)

    def post(self, path, fields, expected=200):
        return self.send(path, urllib.parse.urlencode(fields).encode(), expected=expected)

    def api(self, path, value, expected=200):
        raw = self.send(path, json.dumps(value).encode(), "application/json", expected)
        if expected == 200:
            response = json.loads(raw)
            assert response["ok"], path
            return response["data"]


def playlists(me, other, tracks):
    name = "List" + secrets.token_hex(4)
    queue = [song["id"] for song in tracks[:3]]
    assert len(queue) == 3
    assert "required" in me.post("/Playlists/Create", {"Name": ""}).lower()
    assert "maximum length of 100" in me.post("/Playlists/Create", {"Name": "x" * 101})
    assert "maximum length of 500" in me.post("/Playlists/Create", {"Name": name, "Description": "z" * 501})
    assert name not in me.get("/library")
    print("PASS TC-100 TC-101 TC-102")
    created = me.post("/library/createplaylist", {"name": name})
    pid = int(re.search(r'data-playlist-id="(\d+)"', created)[1])
    details = f"/Playlists/Details/{pid}"
    url = f"/collections/playlist/{pid}?queue=true"
    order = lambda: [t["id"] for t in json.loads(me.get(url))["data"]["tracks"]]
    assert order() == [] and name in me.get("/library?filter=playlists")
    print("PASS TC-98 TC-99")
    edit = {"Id": pid, "Name": name + " updated", "Description": name + " description", "IsPublic": "true"}
    me.post(f"/Playlists/Edit/{pid}", edit)
    assert edit["Description"] in me.get(details) and edit["Name"] in other.get(details)
    me.post(f"/Playlists/Edit/{pid}", dict(edit, IsPublic="false"))
    other.get(details, 404)
    print("PASS TC-103 TC-104")
    for track in queue + queue[:1]:
        me.post("/Playlists/AddTrack", {"playlistId": pid, "trackId": track})
    assert order() == queue
    assert all(f'data-play="{tid}"' in me.get(details) for tid in queue)
    print("PASS TC-105 TC-106")
    change = {"playlistId": pid, "original": queue, "trackIds": queue[::-1]}
    me.api("/Playlists/SaveTracks", change)
    me.api("/Playlists/SaveTracks", change, 409)
    assert order() == queue[::-1]
    me.post("/Playlists/RemoveTrack", {"playlistId": pid, "trackId": queue[1]})
    assert order() == [queue[2], queue[0]]
    assert tracks[1]["title"] in me.get("/Tracks/Details/" + str(queue[1]))
    print("PASS TC-107 TC-108")
    assert name in me.get(f"/Playlists/Delete/{pid}") and name in me.get(details)
    me.post(f"/Playlists/Delete/{pid}", {"id": pid})
    me.get(details, 404)
    assert {t["id"] for t in json.loads(me.get("/Tracks?queue=true"))["data"]["tracks"]} >= set(queue)
    print("PASS TC-110")
    saved = me.api("/Playlists/SaveTracks", {"playlistId": 0, "trackIds": queue, "name": "P" * 100})
    assert [t["id"] for t in json.loads(me.get(f"/collections/playlist/{saved['id']}?queue=true"))["data"]["tracks"]] == queue
    me.api("/Playlists/SaveTracks", {"playlistId": 0, "trackIds": queue, "name": "P" * 101}, 404)
    print("PASS TC-81")


def folders_and_sharing(me, other, tracks):
    # Publish only the generated silent WAV restored by the launch test.
    studio = me.get("/studio/tracks?q=Launch")
    assert "Studio QA" in studio
    tid = re.search(r'/studio/tracks/(\d+)/edit', studio, re.I)[1]
    if 'data-status="Draft"' in studio:
        other.get("/Tracks/Details/" + tid, 404)
        print("PASS TC-233")
        me.post("/studio/togglevisibility", {"id": tid})
    assert "Studio QA" in other.get("/Tracks/Details/" + tid)
    print("PASS TC-234")
    label = "Shelf" + secrets.token_hex(4)
    name = "Queue" + secrets.token_hex(4)
    ids = [track["id"] for track in tracks[:2]]
    pid = me.api("/Playlists/SaveTracks", {"playlistId": 0, "trackIds": ids, "name": name})["id"]
    details = f"/Playlists/Details/{pid}"
    me.post("/library/createfolder", {"name": label})
    find = "/library?filter=folders&q=" + label
    result = me.get(find)
    assert label in result
    path = re.search(r'href="(/library/folders/(\d+))"', result, re.I)
    folder, fid = path.groups()
    print("PASS TC-111")
    options = me.get(folder)
    release = re.search(r'value="release:(\d+)"', options)[1]
    for key in [f"playlist:{pid}", f"track:{ids[0]}", "release:" + release]:
        me.post(folder + "/items", {"itemKey": key})
    content = me.get(folder).split('id="folderContentsTitle"')[-1]
    assert content.count('class="it-library-card"') == 3
    assert name in content and tracks[0]["title"] in content
    assert f'/collections/release/{release}' in content.lower() and folder in me.get(find)
    other.get(folder, 404)
    print("PASS TC-07 TC-112 TC-115")
    remove = next(re.search(r'action="([^"]+/remove)"', card)[1]
                  for card in content.split("</article>") if name in card)
    remaining = me.post(remove, {}).split('id="folderContentsTitle"')[-1]
    assert name not in remaining and remaining.count('class="it-library-card"') == 2
    assert name in me.get(details)
    print("PASS TC-113")
    me.post(folder + "/items", {"itemKey": f"playlist:{pid}"})
    me.post("/library/deletefolder/" + fid, {})
    me.get(folder, 404)
    assert name in me.get(details) and tracks[0]["title"] in me.get("/Tracks/Details/" + str(ids[0]))
    me.get("/collections/release/" + release)
    print("PASS TC-114")
    change = {"playlistId": pid, "original": ids, "trackIds": ids[::-1]}
    for edit in (False, True):
        invite = me.post(f"/Sharing/Invite/{pid}", {"canEdit": str(edit).lower()})
        code = re.search(r'class="vault-code">([A-F0-9]{32})<', invite)[1]
        revoke = re.search(r'action="(/Sharing/Revoke/\d+)"', invite, re.I)[1]
        assert name in other.post("/Sharing/Accept", {"code": code}) and name in other.get(details)
        other.api("/Playlists/SaveTracks", change, 200 if edit else 404)
        saved = json.loads(me.get(f"/collections/playlist/{pid}?queue=true"))["data"]["tracks"]
        assert [t["id"] for t in saved] == (ids[::-1] if edit else ids)
        me.post(revoke, {})
        other.get(details, 404)
    print("PASS TC-158 TC-159 TC-160 TC-161")


def campus(me):
    assert "No results for" in me.get("/search?q=nonexistent" + secrets.token_hex(8))
    assert "Morning Signal" in me.get("/search?q=CCIS")
    by_artist = me.get("/search?q=IskolarTunes+Demo+CCIS")
    assert "Morning Signal" in by_artist and "/artists/" in by_artist.lower()
    print("PASS TC-44 TC-45 TC-46")
    for vibe in ("chill", "focus"):
        me.post("/campus-pulse/vote", {"vibe": vibe})
        checked = re.findall(r'name="vibe" value="(\w+)" checked', me.get("/campus-pulse"))
        assert checked == [vibe]
    me.post("/campus-pulse/withdraw", {})
    assert not re.search(r'name="vibe" value="(\w+)" checked', me.get("/campus-pulse"))
    print("PASS TC-176 TC-177 TC-178")
    assert re.search(r'<progress value="0" max="[1-9]\d*" aria-label="College stamps earned"', me.get("/music-passport"))
    assert "No recorded discoveries" in me.get("/isko-rewind")
    assert "Choose both dates in order" in me.get("/isko-rewind?from=2025-12-01&to=2025-01-01")
    print("PASS TC-182 TC-186 TC-188")
    for case, minutes in enumerate([15, 30, 60, 90], 191):
        page = me.get(f"/semester-soundtrack?minutes={minutes}&allowFallback=true")
        rows = re.findall(r'class="ss-primary ss-play" data-play="(\d+)"[^>]*data-duration="(\d+)"', page)
        assert rows and len({song for song, _ in rows}) == len(rows)
        total = sum(int(duration) for _, duration in rows)
        assert 0 < total <= minutes * 60 and f'<progress value="{total}" max="{minutes * 60}"' in page
        assert "General discovery" in page
        print("PASS TC-" + str(case))
    page = me.get("/semester-soundtrack?minutes=15&college=CCIS&allowFallback=true")
    colleges = re.findall(r'class="ss-primary ss-play"[^>]*data-college="([^"]+)"', page)
    assert colleges and set(colleges) == {"CCIS"}
    print("PASS TC-195 TC-196")


def capsules(me, other):
    path = "/dedication-capsule"
    page = me.get(path + "/compose")
    song = json.loads(me.get("/track-picker/songs?scope=capsule"))["tracks"][0]
    tomorrow, last = re.search(r'type="date" min="([0-9-]+)" max="([0-9-]+)"', page).groups()
    fields = {"Input.Label": secrets.token_hex(8), "Input.Message": secrets.token_hex(10),
              "Input.TrackId": song["id"], "Input.UnlockOnManila": tomorrow}
    for key, value, error in [
        ("UnlockOnManila", date.fromisoformat(tomorrow) - timedelta(days=1), "Choose a future Manila date"),
        ("UnlockOnManila", date.fromisoformat(last) + timedelta(days=1), "Choose a future Manila date"),
        ("Label", "a" * 81, "maximum length of 80"), ("Message", "a" * 501, "maximum length of 500")
    ]:
        result = me.post(path + "/compose", {**fields, "Input." + key: value})
        assert error in result and fields["Input.Label"] not in me.get(path), key
    print("PASS TC-198 TC-199 TC-200 TC-201")
    result = me.post(path + "/compose", fields)
    entry = next(block for block in re.findall(r'<article class="tc-card">(.*?)</article>', result, re.S)
                 if fields["Input.Label"] in block)
    assert "SEALED" in entry and fields["Input.Message"] not in result and song["title"] not in entry
    cid = re.search(r'/dedication-capsule/delete/(\d+)', entry)[1]
    for actor in (me, other):
        assert fields["Input.Message"] not in actor.get(path + "/open/" + cid, 404)
    assert fields["Input.Label"] not in other.get(path)
    other.get(path + "/delete/" + cid, 404)
    print("PASS TC-197 TC-203 TC-206")
    assert fields["Input.Label"] in me.get(path + "/delete/" + cid)
    me.post(path + "/delete/" + cid, {})
    assert fields["Input.Label"] not in me.get(path)
    print("PASS TC-207")


def mixes(me, other, form):
    name = "Mix" + secrets.token_hex(4)
    fields = {"Rule.Name": name, "Rule.Genre": "Electronic"}
    preview = me.post("/Mixes/Preview", fields)
    genres = re.findall(r'data-play="\d+"[^>]*data-genre="([^"]+)"', preview)
    assert genres and set(genres) == {"Electronic"}
    bad = me.post("/Mixes/Preview", {**fields, "Rule.From": "2025-11-02", "Rule.Until": "2025-11-01"})
    assert "Choose a valid upload date range" in bad and name in bad
    print("PASS TC-144 TC-145")
    saved = form(me.post("/Mixes/Save", fields)).fields
    mid = saved["Rule.Id"]
    path = "/Mixes/Index/" + mid
    assert mid != "0" and name in me.get(path) and 'value="Electronic"' in me.get(path)
    other.get(path, 404)
    update = {**fields, "Rule.Id": mid, "Rule.Revision": saved["Rule.Revision"], "Rule.Name": name + " updated"}
    current = form(me.post("/Mixes/Save", update)).fields
    me.post("/Mixes/Save", {**update, "Rule.Name": name + " stale"}, 409)
    assert name + " updated" in me.get(path)
    print("PASS TC-146 TC-149")
    me.post("/Mixes/Delete/" + mid, {"revision": current["Rule.Revision"]})
    me.get(path, 404)
    assert "Morning Signal" in me.get("/Tracks")
    print("PASS TC-148")


def together(me, other, tracks):
    ids = [t["id"] for t in tracks[:2]]
    initial = json.loads(me.get("/Together/Bookmark"))["data"]
    state = {"ids": ids, "trackId": ids[0], "seconds": 1.5, "playing": True, "speed": 2}
    change = {"state": state, "revision": initial["revision"]}
    saved = me.api("/Together/Save", change)
    result = json.loads(me.get("/Together/Bookmark"))["data"]["state"]
    assert result["ids"] == ids and result["seconds"] == 1.5
    me.api("/Together/Clear", saved["revision"])
    assert not json.loads(me.get("/Together/Bookmark"))["data"].get("state")
    print("PASS TC-155 TC-157")
    code = me.api("/Together/Publish", change)["code"]
    assert other.api("/Together/Follow", code)["state"] == state
    state["playing"] = False
    me.api("/Together/Publish", {**change, "code": code})
    assert other.api("/Together/Follow", code)["state"] == state
    me.api("/Together/End", code)
    other.api("/Together/Follow", code, 404)
    print("PASS TC-162 TC-163 TC-165")


def inboxes(me, form):
    def unread(page):
        return int(re.search(r'(\d+) unread', page)[1])

    def listener_count():
        return json.loads(me.get("/notifications/count"))["data"]["unreadCount"]

    def submit(page, command):
        segment = next(f for f in page.split("</form>") if f'value="{command}"' in f)
        markup = segment[segment.rindex("<form"):]
        path = html.unescape(re.search(r'action="([^"]+)"', markup)[1])
        assert urllib.parse.urlsplit(path).path.lower() == "/studio/notifications/update"
        fields = form(markup).fields
        assert fields["tab"] == "unread" and fields["page"] == "1"
        return me.post(path, {**fields, "command": command})

    page = me.get("/studio/notifications?tab=unread")
    assert "request was approved" in page and "request was approved" not in me.get("/notifications")
    before, listener = unread(page), listener_count()
    assert before >= 2
    updated = submit(page, "read")
    assert unread(updated) == before - 1 and listener_count() == listener
    cleared = submit(updated, "all")
    assert unread(cleared) == 0 and listener_count() == listener
    print("PASS TC-252 TC-253")

    # A missing play must still return to the attribute-routed history screen.
    path = "/library/history/remove/0"
    data = {"q": "Morning", "days": 7, "page": 1}
    result = me.post(path, data)
    assert 'id="historyTitle"' in result and 'value="Morning"' in result
    request = urllib.request.Request(BASE + path, data=urllib.parse.urlencode(data).encode(),
                                     headers={"X-Partial": "1", "RequestVerificationToken": me.token})
    with me.client.open(request, timeout=30) as response:
        target = urllib.parse.urlsplit(json.load(response)["data"]["location"])
        assert target.path == "/library/history"
        assert urllib.parse.parse_qs(target.query) == {key: [str(value)] for key, value in data.items()}
    print("PASS filtered history return path for full and partial navigation")


def run_workflows(client, admin, form):
    me, other = Fixture(client, form), Fixture(admin, form)
    tracks = json.loads(me.get("/Tracks?queue=true"))["data"]["tracks"]
    campus(me)
    capsules(me, other)
    mixes(me, other, form)
    playlists(me, other, tracks)
    together(me, other, tracks)
    folders_and_sharing(me, other, tracks)
    inboxes(me, form)
