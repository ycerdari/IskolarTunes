"""Exercise the running Development app on loopback; never targets a remote site."""
import http.cookiejar
import json
import os
import secrets
import urllib.parse
import urllib.request
from html.parser import HTMLParser

BASE = "http://127.0.0.1:5058"
client = urllib.request.build_opener(
    urllib.request.ProxyHandler({}),
    urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()),
)

class Form(HTMLParser):
    def __init__(self, html):
        super().__init__()
        self.token = None
        self.tracks = []
        self.in_tracks = False
        self.feed(html)

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if tag == "input" and attrs.get("name") == "__RequestVerificationToken":
            self.token = attrs.get("value")
        if tag == "select" and attrs.get("name") == "trackId":
            self.in_tracks = True
        if self.in_tracks and tag == "option" and attrs.get("value", "").isdigit():
            self.tracks.append(attrs["value"])

    def handle_endtag(self, tag):
        if tag == "select":
            self.in_tracks = False

def request(path, form=None, token=None):
    headers = {}
    if token:
        headers["RequestVerificationToken"] = token
    body = None if form is None else urllib.parse.urlencode(form).encode()
    with client.open(urllib.request.Request(BASE + path, data=body, headers=headers), timeout=30) as response:
        assert response.status == 200, f"{path}: HTTP {response.status}"
        assert response.url.startswith(BASE + "/"), f"{path}: unexpected redirect"
        return response.read().decode()

home = request("/")
assert "IskolarTunes" in home
print("PASS guest home HTTP 200")

guest_audit = request("/admin/audit")
assert "Input.Password" in guest_audit and "Completed administrative actions" not in guest_audit
print("PASS guest redirected away from audit history")

login = request("/Identity/Account/Login")
token = Form(login).token
assert token, "Login antiforgery token missing"
home = request("/Identity/Account/Login", {
    "Input.Email": os.environ["App__AdminEmail"],
    "Input.Password": os.environ["Seed__AdminPassword"],
    "Input.RememberMe": "false",
    "__RequestVerificationToken": token,
})
assert 'id="sigDock"' in home, "Sign-in did not reach authenticated Discover"
print("PASS sign-in and authenticated Discover")

page = request("/dedications")
assert 'id="dedicationsWall"' in page and 'id="sigDock"' in page
wall = request("/dedications/wall")
assert 'id="dedicateBtn"' in wall and 'data-dedication-url' in wall
assert "function" in request("/js/dedications.js")
print("PASS Dedications page, seeded board, and JavaScript asset")

composer = request("/dedications/compose")
form = Form(composer)
assert form.token and form.tracks, "Composer missing antiforgery token or seeded tracks"
message = "Launch smoke note " + secrets.token_hex(5)
created = json.loads(request("/dedications/create", {
    "toName": "Launch QA", "trackId": form.tracks[0], "message": message,
    "fromName": "QA", "sendAnonymously": "false", "privacy": "Private",
    "paperTemplate": "notebook", "paperColor": "pink", "handwriting": "diary",
    "sticker": "star",
}, form.token))
assert created["ok"], "Create failed"
note_id = created["data"]["id"]
assert message in request("/dedications/wall?filter=mine")
assert message not in request("/dedications/wall?filter=public")
reader = request(f"/dedications/details/{note_id}")
assert message in reader and "data-ded-delete" in reader
print("PASS private note creation, owner board, public exclusion and reader")

def action(path, fields):
    assert json.loads(request(path, fields, form.token))["ok"], f"{path} failed"

action(f"/dedications/archive/{note_id}", {"archived": "true"})
assert message in request("/dedications/wall?filter=archived")
action(f"/dedications/archive/{note_id}", {"archived": "false"})
assert message in request("/dedications/wall?filter=mine")
action(f"/dedications/delete/{note_id}", {})
assert message not in request("/dedications/wall?filter=mine")
print("PASS archive, restore and delete through live HTTP endpoints")

# Only the disposable, seeded loopback application is used here.
marker = "Audit QA " + secrets.token_hex(5)
for action_name in ["delete", "restore"]:
    request("/admin/content/" + action_name, {
        "type": "tracks", "id": form.tracks[0], "auditReason": marker,
        "__RequestVerificationToken": form.token,
    })
history = request("/admin/audit?" + urllib.parse.urlencode({"search": marker}))
assert "Content archived" in history and "Content restored" in history
assert history.index("Content restored") < history.index("Content archived")
assert "Content archived" not in request("/admin/audit?search=" + secrets.token_hex(16))
print("PASS admin archive, restore, searchable history and newest-first ordering")
