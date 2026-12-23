"""Exercise the running Development app on loopback; never targets a remote site."""
import base64
import hmac
import http.cookiejar
import http.client
import re
import time
import urllib.error
import json
import os
import secrets
import subprocess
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
        self.fields = {}
        self.tracks = []
        self.in_tracks = False
        self.feed(html)

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if tag == "input" and attrs.get("type") == "hidden":
            self.fields[attrs.get("name")] = attrs.get("value")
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
assert "data-guest-discovery" in home and 'id="itLibraryLink"' not in home
for path in ["/Tracks", "/catalogues", "/catalogues?genre=Electronic", "/search?q=Morning"]:
    guest_page = request(path)
    assert "data-guest-discovery" in guest_page and "Morning Signal" in guest_page, path
    assert "data-play=" not in guest_page and "Input.Password" not in guest_page
assert 'id="booth"' in home and 'id="songs"' in home and 'id="artists"' in home
assert 'Artista ng Bayan' in home and 'data-sampler="yes"' in home
assert home.count('class="song"') == 6 and home.count('class="artist-card"') == 6
assert '/css/guest.css?v=' in home and '/js/guest.js?v=' in home
assert '/js/player.js' not in home and '<audio controls' not in home
tracks = request("/Tracks")
preview_id = re.search(r'data-src="/media/preview/([0-9]+)"', tracks)[1]
artist_path = re.search(r'href="(/artists/[^"]+)"', tracks)[1]
assert "data-guest-discovery" in request(artist_path)
assert "data-guest-discovery" in request("/Tracks/Details/" + preview_id)
with client.open(BASE + "/media/preview/" + preview_id, timeout=20) as response:
    clip = response.read()
    assert clip.startswith(b"RIFF") and len(clip) == 44 + 4 * 22050 * 2
    assert "no-store" in response.headers["Cache-Control"]
for path in ["/media/audio/" + preview_id, "/Library", "/Tracks?queue=true", "/search?q=Morning&queue=true"]:
    # Inspect the challenge itself. Following it would consume the login page rate limit.
    connection = http.client.HTTPConnection("127.0.0.1", 5058, timeout=20)
    try:
        connection.request("GET", path)
        response = connection.getresponse()
        assert response.status == 302, (path, response.status)
        login = urllib.parse.urlsplit(response.getheader("Location"))
        assert login.path == "/Identity/Account/Login", path
        query = {k.lower(): v for k, v in urllib.parse.parse_qs(login.query).items()}
        assert query.get("returnurl") == [path], (path, query)
    finally:
        connection.close()
print("PASS guest discovery, sample duration, protected full audio, library and queues")
privacy = request("/Home/Privacy")
for bundle in ("css/listener.bundle.css", "css/appearance.bundle.css", "css/edition.bundle.css",
               "js/requests.bundle.js", "js/controls.bundle.js", "js/features.bundle.js"):
    assert "/" + bundle + "?v=" not in home
    assert "/" + bundle + "?v=" in privacy, f"Missing versioned {bundle}"
    asset = request("/" + bundle)
    assert len(asset) > 1000 and "<!doctype html" not in asset.lower()
assert "/css/admin.css" not in home and "/css/dedications-scrapbook.css" not in home
print("PASS versioned frontend bundles and guest stylesheet selection")

inquiry = "Inquiry " + secrets.token_hex(6)
assert "sent to the review team" in request("/copyright", {
    "email": "review@example.invalid", "work": inquiry, "__RequestVerificationToken": Form(privacy).token})
assert "Republic Act No. 10173" in privacy and 'value="privacy"' in privacy
privacy_marker = "Privacy " + secrets.token_hex(6)
assert "sent to the review team" in request("/copyright", {
    "topic": "privacy", "email": "privacy@example.invalid", "work": privacy_marker,
    "__RequestVerificationToken": Form(privacy).token})
assert "Input.Password" in request("/admin/reports/1/preview")
print("PASS guests can contact staff but cannot preview reports")

guest_audit = request("/admin/audit")
assert "Input.Password" in guest_audit and "Completed administrative actions" not in guest_audit
print("PASS guest redirected away from audit history")

# Disposable local accounts only. Do not print the setup key, passwords or recovery codes.
account = "/Identity/Account/"
def sign_in(email, password, login_page=None):
    token = Form(login_page or request(account + "Login")).token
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
        applicant_address, applicant_password = address, password
        fields.update({"Input.College": "CSSD", "Input.StageName": "Artist" + secrets.token_hex(4),
                       "Input.RightsConfirmed": "true"})
        invalid = request(register_path, fields)
        assert "Enter an HTTPS link" in invalid and "Describe your contribution" in invalid
        assert 'name="Input.SampleUrl"' in invalid and 'name="Input.Contribution"' in invalid
        fields.update({"Input.SampleUrl": "https://music.example.org/demo",
                       "Input.Contribution": "I played the guitar on <demo>.",
                       "__RequestVerificationToken": Form(invalid).token})
        print("PASS incomplete artist applications are blocked before user creation")
    notice = request(register_path, fields)
    assert "Check your email" in notice and "confirm-link" not in notice, route
    # Use the sign-in form returned by the redirect. Avoid redundant requests in the auth rate window.
    login_page = request("/admin/audit")
    assert "Input.Password" in login_page
    assert "Invalid login attempt" in sign_in(address, password, login_page)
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

admin_pages = {}
for section, title in [("", "Review desk"), ("/users", "Manage accounts"), ("/content", "Manage content"),
                       ("/reports", "Content reports"), ("/artists", "Artist applications"), ("/audit", "Audit history")]:
    with client.open(BASE + "/admin" + section, timeout=30) as response:
        assert "no-store" in response.headers.get("Cache-Control", ""), section
        console = response.read().decode()
    assert title in console and 'class="admin-shell"' in console and 'id="sigDock"' not in console, section
    assert 'id="acConfirm"' in console and "/css/admin.css" in console and "/js/admin.js" in console
    assert 'aria-current="page"' in console and "listener.bundle.css" not in console
    admin_pages[section.strip("/") or "overview"] = console
assert privacy_marker in request("/admin/reports?status=open&queue=inquiries")
assert privacy_marker not in request("/admin/reports?status=resolved")
assert inquiry not in request("/admin/reports?queue=notes")
assert 'launch-qa@example.invalid' in request("/admin/users?status=active&role=Admin&search=launch-qa")
assert 'name="SourceUserId"' in request("/admin/users?sourceSearch=empty&destinationSearch=launch-qa")
assert 'Page 2' in request("/admin/content?type=tracks&pageNumber=2&search=Morning")
assert 'Morning Signal' in request("/admin/content?type=tracks&search=Morning")
print("PASS dedicated admin layout, no-store, public inquiries, account, report and catalogue filters")

page = request("/dedications")
assert 'id="dedicationsWall"' in page and 'id="sigDock"' in page
wall = request("/dedications/wall")
assert 'id="dedicateBtn"' in wall and 'data-dedication-url' in wall
assert "function" in request("/js/dedications.js")
print("PASS Dedications page, seeded board, and JavaScript asset")

composer = request("/dedications/compose")
form = Form(composer)
assert form.token and form.tracks, "Composer missing antiforgery token or seeded tracks"
for scope in ("report", "capsule", "dedication"):
    songs = json.loads(request("/track-picker/songs?scope=" + scope))
    assert 0 < len(songs["tracks"]) <= 30
    assert set(songs["tracks"][0]) == {"id", "title", "artistName", "hasCover"}
    title = songs["tracks"][0]["title"]
    match = json.loads(request("/track-picker/songs?" + urllib.parse.urlencode({"scope": scope, "search": title})))
    assert any(t["title"] == title for t in match["tracks"])
assert 'name="Input.TrackId"' in request("/dedication-capsule/compose")
playlist = request("/Playlists/Create", {"Name": "Picker QA", "IsPublic": "false",
    "__RequestVerificationToken": form.token})
playlist_id = Form(playlist).fields["playlistId"]
choices_url = "/track-picker/songs?scope=playlist&playlistId=" + playlist_id
chosen = json.loads(request(choices_url))["tracks"][0]["id"]
request("/Playlists/AddTrack", {"playlistId":playlist_id, "trackId":chosen, "__RequestVerificationToken":form.token})
assert all(t["id"] != chosen for t in json.loads(request(choices_url))["tracks"])
print("PASS shared picker projections, search, capsule field and playlist membership")
assert 'data-play=' in request("/Tracks")
detail = request(f"/Tracks/Details/{chosen}")
assert 'data-play=' in detail and 'data-bulk="save"' in detail and 'data-bulk="share"' in detail
assert "<dt>Duration</dt>" in detail and "Report track" in detail
discover = request("/")
assert 'data-spot-details=' in discover and 'class="it-shelf-title" data-nav' in discover
assert discover.index('id="shelf"') < discover.index('class="campus-links"')
browse = request("/catalogues")
assert "genre-panel" in browse and "released in 7 days" in browse and "with plays" in browse
assert 'class="is-empty"' not in browse
assert "Campus charts" in request("/Tracks/Trending") or "Fair Rotation" in request("/Tracks/Trending")
print("PASS signed-in discovery links, track actions, charts and populated Browse facets")
csrf = {"__RequestVerificationToken": form.token}
request("/library/createfolder", dict(csrf, name="Folder QA"))
folders = request("/library?filter=folders")
assert "Folder QA" in folders and "Picker QA" not in folders
folder_path = re.search(r'href="(/library/folders/\d+)"', folders, re.I).group(1)
folder = request(folder_path + "?find=Picker")
key = "playlist:" + playlist_id
assert f'value="{key}"' in folder and 'name="itemKey"' in folder
updated = request(folder_path + "/items", dict(csrf, find="Picker", choices="1", itemKey=key))
assert "Picker QA" in updated and f'value="{key}"' not in updated and 'value="Picker"' in updated
assert 'id="shared-playlists"' in request("/Together")
invited = request("/Sharing/Invite/" + playlist_id, dict(csrf, canEdit="false"))
assert re.search(r'class="vault-code">[A-F0-9]{32}<', invited)
revoke = re.search(r'action="(/Sharing/Revoke/\d+)"', invited, re.I).group(1)
assert "Playlist access revoked." in request(revoke, csrf)
print("PASS folder filter, search, add, invitation and revoke")
assert "Picker QA" in request("/library")
queue = json.loads(request("/Tracks?queue=true"))["data"]["tracks"]
assert queue and len(queue) <= 60
target = queue[0]
for expected in (not target["liked"], target["liked"]):
    summary = json.loads(request("/Tracks/ToggleLike", {"id": target["id"]}, form.token))["data"]
    assert summary["liked"] == expected
    assert summary["favoriteCount"] == json.loads(request("/Tracks/FavoriteCount"))["count"]
    refreshed = json.loads(request("/Tracks?queue=true"))["data"]["tracks"]
    assert next(t for t in refreshed if t["id"] == target["id"])["liked"] == expected
print("PASS Library, track details, queue and like totals before and after restoring likes")
report_page = request("/settings/report?trackId=" + form.tracks[0])
report_marker = "Check credits " + secrets.token_hex(6)
submission = {"trackId": form.tracks[0], "category": "Misleading credits", "reason": report_marker,
              "direct": "true", "__RequestVerificationToken": Form(report_page).token}
assert "submitted for review" in request("/settings/report-content", submission)
assert "already reported" in request("/settings/report-content", submission)
reports = request("/admin/reports")
assert inquiry in reports and reports.count(report_marker) == 1 and "/preview" in reports
assert 'data-preview' in reports and '<audio' not in reports
assert report_marker not in request("/admin/reports?queue=inquiries")
admin_pages["reports"] = reports
print("PASS direct reports, duplicate prevention and administrator review")

# A public label alone must not address an account.
assert 'data-dedication-url' in page
code = re.search(r'aria-label="My dedication code" value="([a-f0-9]{32})"', wall).group(1)
assert json.loads(request("/dedications/songs?page=1"))["tracks"]
directed = "Delivered " + secrets.token_hex(6)
created = json.loads(request("/dedications/create", {
    "toName": "QA", "trackId": form.tracks[0], "message": directed,
    "fromName": "ForgedSignature", "recipientCode": code, "privacy": "Public",
}, form.token))
assert created["ok"]
personal = request("/dedications/wall?filter=for-you")
assert directed in personal and "ForgedSignature" not in personal and "data-ded-delete" in personal
assert directed not in request("/dedications/wall?filter=for-you&page=2")
assert directed in request("/dedications/wall?filter=public")
print("PASS server-rendered board, searchable songs, signature protection and directed delivery")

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
    returned = request("/admin/content/" + action_name, {
        "type": "tracks", "id": form.tracks[0], "auditReason": marker,
        "filter.pageNumber": "2", "filter.search": "ReturnFilter", "filter.includeDeleted": "true",
        "filter.controller": "Home", "__RequestVerificationToken": form.token,
    })
    assert "Manage content" in returned and 'value="ReturnFilter"' in returned and "Page 2" in returned
history = request("/admin/audit?" + urllib.parse.urlencode({"search": marker}))
assert "Content archived" in history and "Content restored" in history
assert history.index("Content restored") < history.index("Content archived")
assert "Content archived" not in request("/admin/audit?search=" + secrets.token_hex(16))
print("PASS admin archive, restore, searchable history and newest-first ordering")

# Keep two independent cookie jars. This fixture stays on the workflow's disposable SQL Server.
queue = request("/admin/artists")
admin_pages["artists"] = queue
admin_pages["audit"] = request("/admin/audit?days=7")
assert marker in admin_pages["audit"]
if os.environ.get("ISKOLARTUNES_LAUNCH_FIXTURE") == "isolated-docker":
    from admin_browser import check_admin_layouts
    check_admin_layouts(admin_pages)
assert "Awaiting email confirmation" in queue and "music.example.org" in queue
assert "&lt;demo&gt;" in queue and 'name="sampleReviewed"' not in queue
initial = Form(queue)
decision = {key: initial.fields[key] for key in ["id", "submissionId", "__RequestVerificationToken"]}
decision["sampleReviewed"] = "true"
assert "Awaiting email confirmation" in request("/admin/approve", decision)
assert 'name="SampleUrl"' in request("/artists/become")
print("PASS unconfirmed artist cannot be approved and reviewer sees encoded evidence")

if os.environ.get("ISKOLARTUNES_LAUNCH_FIXTURE") == "isolated-docker":
    # Model a confirmed mailbox without sending mail. Only the freshly created .invalid account is eligible.
    assert re.fullmatch(r"[0-9a-f]{12}@example[.]invalid", applicant_address)
    subprocess.run(["docker", "exec", "-i", "iskolar-qa", "sh", "-c",
                    '/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$MSSQL_SA_PASSWORD" '
                    '-C -b -I -d IskolarTunesLaunchTest'],
                   input=f"UPDATE AspNetUsers SET EmailConfirmed=1 WHERE Email='{applicant_address}' AND EmailConfirmed=0;\nGO\n",
                   text=True, check=True)
    queue = request("/admin/artists")
    assert 'name="sampleReviewed"' in queue
    reason = "Please add your songwriting credit " + secrets.token_hex(6)
    assert "Artist application rejected" in request("/admin/reject", {**decision, "reason": reason})
    admin_client = client
    client = urllib.request.build_opener(
        urllib.request.ProxyHandler({}), urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
    sign_in(applicant_address, applicant_password)
    try:
        with client.open(BASE + "/admin/reports", timeout=30) as denied:
            assert "accessdenied" in denied.url.lower() and 'class="admin-shell"' not in denied.read().decode()
    except urllib.error.HTTPError as denied:
        assert denied.code == 403
    print("PASS authenticated artist denied access to admin reports")
    status = request("/Account/ArtistPending")
    assert reason in status and reason in request("/studio/notifications")
    prior = Form(status)
    assert prior.fields["SubmissionId"] == decision["submissionId"]
    reapply = "/Account/ArtistPending?handler=Reapply"
    revision = {"__RequestVerificationToken": prior.token, "SubmissionId": prior.fields["SubmissionId"],
                "Input.SampleUrl": "https://music.example.org/revised",
                "Input.Contribution": "I wrote the chorus and played guitar on the demo."}
    assert "Confirm that you have the rights" in request(reapply, revision)
    revision["Input.RightsConfirmed"] = "true"
    assert "pending review" in request(reapply, revision)
    assert "You can save drafts" in request("/studio")
    print("PASS rejection feedback in status and inbox, fresh consent and draft-only resubmission")

    artist_client, client = client, admin_client
    queue = request("/admin/approve", decision)
    assert "application changed" in queue and "revised" in queue
    current = Form(queue)
    assert current.fields["submissionId"] != decision["submissionId"]
    private_note = "QA verified sample " + secrets.token_hex(5)
    approved = request("/admin/approve", {**decision, "submissionId": current.fields["submissionId"],
                       "__RequestVerificationToken": current.token, "reason": private_note})
    assert "Artist approved" in approved
    assert private_note in request("/admin/audit?" + urllib.parse.urlencode({"search": private_note}))
    client = artist_client
    inbox = request("/studio/notifications")
    assert "request was approved" in inbox and private_note not in inbox
    assert "Approved artist" in request("/studio")
    print("PASS stale decision blocked, current application approved, artist access and private audit record")

    # Use the newly approved artist and a generated one-second silent WAV in this disposable app.
    import io
    import wave
    upload = request("/studio/upload")
    genre = re.search(r'name="GenreIds"[^>]*value="(\d+)"', upload).group(1)
    data = io.BytesIO()
    with wave.open(data, "wb") as wav:
        wav.setparams((1, 2, 8000, 0, "NONE", "not compressed"))
        wav.writeframes(bytes(16000))
    boundary = "Studio" + secrets.token_hex(10)
    fields = {"__RequestVerificationToken": Form(upload).token, "GenreIds": genre, "Title": "Studio QA",
              "Visibility": "Draft", "ReleaseTitle": "Launch EP", "ReleaseType": "EP", "RightsConfirmed": "true"}
    payload = b"".join(f'--{boundary}\r\nContent-Disposition: form-data; name="{k}"\r\n\r\n{v}\r\n'.encode()
                       for k, v in fields.items())
    payload += (f'--{boundary}\r\nContent-Disposition: form-data; name="AudioFile"; filename="qa.wav"\r\n'
                'Content-Type: audio/wav\r\n\r\n').encode() + data.getvalue() + f"\r\n--{boundary}--\r\n".encode()
    with client.open(urllib.request.Request(BASE + "/studio/upload", data=payload, headers={
            "Content-Type": "multipart/form-data; boundary=" + boundary, "X-Studio-Upload": "1"}), timeout=30) as response:
        assert json.load(response)["redirect"].lower() == "/studio/tracks"
    catalog = request("/studio/tracks?q=Launch&status=Draft&sort=likes")
    assert "Studio QA" in catalog and "data-preview-url" in catalog and "<audio" not in catalog
    assert "Studio QA" not in request("/studio/tracks?status=Public")
    assert "No active takedowns" in request("/studio/tracks?status=TakenDown")
    assert "Studio QA" in request("/studio?days=28") and "Listening trends" in request("/studio")
    assert "data-preview-url" in request("/studio/preview")
    # The query remains in the search field. Check the rendered results and media controls.
    preview = request("/studio/preview?search=Studio%20QA")
    assert 'value="Studio QA"' in preview and "No songs match your search." in preview
    assert "data-preview-url" not in preview and "it-studio-preview-row" not in preview
    options = json.loads(request("/studio/release-options?type=EP&q=Launch"))
    assert [item["title"] for item in options["items"]] == ["Launch EP"]
    assert not json.loads(request("/studio/release-options?type=Single"))["items"]
    track_id = re.search(r'/studio/tracks/(\d+)/edit', catalog, re.I).group(1)
    assert "Launch EP" in request("/studio/tracks/" + track_id + "/edit")
    result = request("/studio/delete", {"id": track_id, "__RequestVerificationToken": Form(catalog).token})
    assert "Moved to Trash" in result and "data-preview-url" not in result
    trash = request("/studio/trash")
    assert "Studio QA" in trash and "Protected until" in trash
    restore = Form(trash)
    restored = request("/studio/trash/restore", {"id": track_id, "version": restore.fields["version"],
                                                 "__RequestVerificationToken": restore.token})
    assert "Track restored as a draft" in restored and 'data-status="Draft"' in restored
    print("PASS Artist Studio WAV upload, analytics, status, release search, previews, Trash and restore")

    from part_vii_workflows import run_workflows
    run_workflows(artist_client, admin_client, Form)
    if os.environ.get("ISKOLARTUNES_BROWSER_QA") == "1":
        from part_vii_browser import check_browser
        jar = next(handler.cookiejar for handler in artist_client.handlers
                   if isinstance(handler, urllib.request.HTTPCookieProcessor))
        cookies = [{"name": cookie.name, "value": cookie.value, "url": BASE} for cookie in jar]
        check_browser(cookies)
        if (os.getenv("GITHUB_ACTIONS") == "true" and os.getenv("RUNNER_OS") == "Linux"
                or os.getenv("ISKOLARTUNES_MPRIS_QA") == "1"):
            import sys
            # A separate desktop session prevents controlling any other browser or player.
            subprocess.run(["dbus-run-session", "--", "xvfb-run", "-a", sys.executable,
                            os.path.join(os.path.dirname(__file__), "part_vii_mpris.py")],
                           input=json.dumps(cookies), text=True, check=True, timeout=90)
