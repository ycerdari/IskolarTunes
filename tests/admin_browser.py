"""Render isolated, server-generated admin pages at phone and desktop sizes in Chrome."""
from html import escape
from pathlib import Path
import re
import shutil
import subprocess
import tempfile


def check_admin_layouts(pages, executable=None):
    chrome = executable or shutil.which("google-chrome") or shutil.which("chromium")
    if not chrome:
        raise RuntimeError("The admin layout check requires Chrome or Chromium")
    assets = Path("wwwroot")
    css = "\n".join((assets / name).read_text() for name in ("lib/bootstrap/dist/css/bootstrap.min.css", "css/admin.css"))
    scripts = "\n".join((assets / "js" / name).read_text() for name in
                        ("theme-init.js", "after-class-feedback.js", "admin.js"))
    # Each iframe uses the real view and local assets. Never pass cookies, send a form,
    # follow links, load external resources or print rendered account details to the log.
    check = """
    const failures = [];
    for (const frame of document.querySelectorAll('iframe')) {
        const doc = frame.contentDocument;
        const root = doc.documentElement;
        const error = reason => failures.push(frame.title + '-' + reason);
        if (!doc.querySelector('.admin-shell main')) { error('shell'); continue; }
        for (const size of [16,20]) {
            root.style.fontSize = size + 'px';
            for (const theme of ['dark','light']) {
                root.dataset.bsTheme = theme;
                if (root.scrollWidth > root.clientWidth + 1) error(theme + size + '-overflow');
                for (const control of doc.querySelectorAll('button, input, select, textarea, summary, nav a')) {
                    const r = control.getBoundingClientRect();
                    if (r.width && (r.left < -1 || r.right > root.clientWidth + 1)) error('control');
                }
            }
        }
        doc.getElementById('themeToggle').click();
        if (root.dataset.bsTheme !== 'dark') error('theme');
        const form = doc.querySelector('form[data-review]');
        if (form) {
            const submit = new frame.contentWindow.Event('submit', { bubbles: true, cancelable: true });
            if (form.dispatchEvent(submit) || !doc.querySelector('dialog[open]')) error('confirm');
            else doc.querySelector('dialog[open]').close('cancel');
        }
    }
    document.body.textContent = failures.length ? 'FAIL ' + [...new Set(failures)].join(' ') : 'ADMIN_LAYOUT_PASS';
    """
    with tempfile.TemporaryDirectory() as tmp:
        frames = []
        for name, page in pages.items():
            body = re.search(r'<body[^>]*>.*?</body>', page, flags=re.S)[0]
            body = re.sub(r'<script\b.*?</script>', '', body, flags=re.S)
            body = re.sub(r'<input[^>]+type="hidden"[^>]*>', '', body)
            html = f"""<!doctype html><html data-bs-theme="dark"><head>
                <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; form-action 'none'">
                <style>{css}</style></head>{body}<script>{scripts}</script></html>"""
            for width in (320, 768, 1440):
                frames.append(f'<iframe title="{name}-{width}" width="{width}" height="920" srcdoc="{escape(html)}"></iframe>')
        path = Path(tmp, "admin.html")
        path.write_text('<!doctype html><meta charset="utf-8"><body>' + ''.join(frames) + '<script>window.onload=()=>{' + check + '}</script>')
        run = subprocess.run([chrome, '--headless', '--disable-gpu', '--disable-background-networking',
                              '--user-data-dir=' + tmp + '/profile', '--dump-dom', path.as_uri()],
                             capture_output=True, timeout=60, text=True)
        if '<body>ADMIN_LAYOUT_PASS</body>' not in run.stdout:
            failure = re.search(r'<body>FAIL ([A-Za-z0-9 -]{1,1000})</body>', run.stdout)
            raise AssertionError(failure[1] if failure else f"Chrome check failed (exit {run.returncode})")
        print(f"PASS admin Chrome layouts, theme and confirmation checks ({len(frames) * 4} combinations)")
