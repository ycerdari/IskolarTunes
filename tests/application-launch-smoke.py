"""Exercise the running Development app on loopback; never targets a remote site."""
import base64
import hmac
import http.cookiejar
import re
import time
import urllib.error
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

# Disposable local accounts only. Do not print the setup key, passwords or recovery codes.
account = "/Identity/Account/"
def sign_in(email, password):
    token = Form(request(account + "Login")).token
    assert token, "Login antiforgery token missing"
    return request(account + "Login", {
        "Input.Email": email, "Input.Password": password, "Input.RememberMe": "false",
        "__RequestVerificationToken": token,
    })

for route in ["Register", "ArtistRegister"]:
    register_path = "/Account/ArtistRegister" if route == "ArtistRegister" else account + route
    address = secrets.token_hex(6) + "@example.invalid"
    password = "Aa1!" + secrets.token_hex(14)
    fields = {"Input.FullName": "Local tester", "Input.Email": address,
              "Input.Password": password, "Input.ConfirmPassword": password,
              "__RequestVerificationToken": Form(request(register_path)).token}
    if route == "ArtistRegister":
        fields.update({"Input.College": "CCIS", "Input.StageName": "Artist" + secrets.token_hex(4),
                       "Input.RightsConfirmed": "true"})
    notice = request(register_path, fields)
    assert "Check your email" in notice and "confirm-link" not in notice, route
    assert "Input.Password" in request("/admin/audit")
    assert "Invalid login attempt" in sign_in(address, password)
    print("PASS", route, "requires email confirmation before access")

assert os.environ["App__AdminEmail"] == "launch-qa@example.invalid"
def admin_login():
    return sign_in(os.environ["App__AdminEmail"], os.environ["Seed__AdminPassword"])

setup = admin_login()
assert "Administrator access requires" in setup
assert "Administrator access requires" in request("/admin/audit")
assert "Administrator access requires" in request("/dedications")
# Generate the current verification code solely for this newly seeded loopback fixture.
key = base64.b32decode("".join(re.search(r"<kbd>([^<]+)</kbd>", setup)[1].upper().split()))
def fixture_code():
    counter = (int(time.time()) // 30).to_bytes(8, "big")
    mac = hmac.digest(key, counter, "sha1")
    pos = mac[-1] & 15
    return f"{(int.from_bytes(mac[pos:pos+4], 'big') & 0x7fffffff) % 1000000:06d}"

codes_page = request(account + "Manage/EnableAuthenticator", {
    "Input.Code": fixture_code(), "__RequestVerificationToken": Form(setup).token,
})
codes = re.findall(r'<code class="recovery-code">([^<]+)</code>', codes_page)
assert len(codes) == 10, "Enrollment must issue recovery codes"
assert "Completed administrative actions" in request("/admin/audit")
try:
    request(account + "Manage/Disable2fa")
    raise AssertionError("An admin must not be allowed to disable the second factor")
except urllib.error.HTTPError as error:
    assert error.code == 403
print("PASS forced administrator enrollment, recovery code issuance and disable protection")

def sign_out():
    request(account + "Logout", {"__RequestVerificationToken": Form(request("/dedications/compose")).token})

sign_out()
challenge = admin_login()
assert "Input.TwoFactorCode" in challenge and "Input.RememberMachine" not in challenge
home = request(account + "LoginWith2fa", {
    "Input.TwoFactorCode": fixture_code(), "__RequestVerificationToken": Form(challenge).token,
})
assert 'id="sigDock"' in home, "Authenticator did not reach Discover"
sign_out()
assert "Input.TwoFactorCode" in admin_login()
recovery = request(account + "LoginWithRecoveryCode")
home = request(account + "LoginWithRecoveryCode", {
    "Input.RecoveryCode": codes[0], "__RequestVerificationToken": Form(recovery).token,
})
assert 'id="sigDock"' in home, "Recovery did not reach Discover"
print("PASS authenticator and recovery sign-in with authenticated Discover")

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
