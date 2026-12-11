"""Prepares the published app for GitHub Pages.

Usage: python prepare-pages.py <published wwwroot folder> <base path, e.g. /YouTubeComments/>

- Points <base href> at the path the site is served from, so links and files resolve under it.
- Adds a Content Security Policy. Comments contain HTML from YouTube, and the API key is kept in the
  browser, so only the app's own scripts may run and data may only be sent to Google's API. The inline
  import map that .NET generates is allowed by its hash, which changes with every build.
- Copies index.html to 404.html: GitHub Pages serves it for addresses like /comments/<id>, and the app
  then shows the right page.
- Adds .nojekyll, so GitHub Pages serves the _framework folder as-is.
"""

import base64
import hashlib
import pathlib
import re
import sys

root = pathlib.Path(sys.argv[1])
base_path = sys.argv[2]
if not base_path.startswith("/") or not base_path.endswith("/"):
    sys.exit("The base path must start and end with a slash.")

index = root / "index.html"
html = index.read_text(encoding="utf-8")

html, count = re.subn(r'<base href="[^"]*"\s*/?>', f'<base href="{base_path}"/>', html)
if count != 1:
    sys.exit("index.html has no <base href> to replace.")

import_map = re.search(r'<script type="importmap">(.*?)</script>', html, re.S)
if not import_map:
    sys.exit("index.html has no import map.")
import_map_hash = base64.b64encode(hashlib.sha256(import_map.group(1).encode("utf-8")).digest()).decode()

policy = "; ".join([
    "default-src 'self'",
    f"script-src 'self' 'wasm-unsafe-eval' 'sha256-{import_map_hash}'",
    "style-src 'self' 'unsafe-inline'",
    "img-src 'self' data: https:",
    "connect-src 'self' https://youtube.googleapis.com https://www.googleapis.com",
    "object-src 'none'",
    "base-uri 'self'",
    "form-action 'self'",
])
html = html.replace(
    '<meta charset="utf-8"/>',
    f'<meta charset="utf-8"/>\n    <meta http-equiv="Content-Security-Policy" content="{policy}"/>',
    1)
if "Content-Security-Policy" not in html:
    sys.exit("Couldn't add the Content Security Policy.")

index.write_text(html, encoding="utf-8")
(root / "404.html").write_text(html, encoding="utf-8")
(root / ".nojekyll").touch()

# The precompressed copies of index.html would still have the old contents.
for stale in ("index.html.br", "index.html.gz"):
    (root / stale).unlink(missing_ok=True)

print(f"Prepared {root} for {base_path}")
