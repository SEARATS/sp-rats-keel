"""release-check: what GitHub Actions confirms for every Keel release (.github/workflows/release-check.yml).

  python -I tools/release-check.py stage <dist folder>          the program files of a build with their SHA-256 (Markdown)
  python -I tools/release-check.py verify <tag> <dist folder>   compare the build with the release zip, check the shared scan digests,
                                                                write the result to the run's summary

The dist folder is what tools/package.ps1 staged on the runner from the tagged commit, with the same SDK (global.json) and the
same pinned references (tools/refs.ps1) as the developer's release build, so every program file must match.
Needs GITHUB_TOKEN and GITHUB_REPOSITORY (set by Actions). SCANNED_DIGESTS binds verification to the CI scan. Standard library only.
"""
import hashlib
import io
import json
import os
import re
import sys
import time
import urllib.request
import zipfile
from pathlib import Path

def is_program(data):
    return data[:2] == b"MZ"


def stage_files(folder):
    """{relative posix path: sha256} of every program file (by its first bytes: Keel ships a DLL named .bin)."""
    out = {}
    for path in sorted(Path(folder).rglob("*")):
        if path.is_file():
            data = path.read_bytes()
            if is_program(data):
                out[path.relative_to(folder).as_posix()] = hashlib.sha256(data).hexdigest()
    return out


def zip_files(data):
    """{path inside the install folder: sha256} of every program file in the release zip (its root folder taken off)."""
    out = {}
    with zipfile.ZipFile(io.BytesIO(data)) as z:
        for name in z.namelist():
            if not name.endswith("/"):
                body = z.read(name)
                if is_program(body):
                    out[name.split("/", 1)[1] if "/" in name else name] = hashlib.sha256(body).hexdigest()
    return out


def call(url, token=None, method="GET", body=None, headers=None, raw=False):
    request = urllib.request.Request(url, data=body, method=method, headers={"User-Agent": "keel-release-check", **(headers or {})})
    if token:
        request.add_header("Authorization", f"Bearer {token}")
    with urllib.request.urlopen(request, timeout=300) as response:
        payload = response.read()
    return payload if raw else json.loads(payload or b"null")


def github(path, method="GET", body=None):
    return call(f"https://api.github.com/repos/{os.environ['GITHUB_REPOSITORY']}{path}", os.environ["GITHUB_TOKEN"], method,
                json.dumps(body).encode() if body is not None else None, {"Accept": "application/vnd.github+json"})


def wait_for_zip(tag):
    """The release and its zip. The developer's tool attaches the zip right after it creates the release: wait up to 20 minutes."""
    for _ in range(40):
        release = github(f"/releases/tags/{tag}")
        found = [a for a in release["assets"] if a["name"].endswith(".zip") and a["state"] == "uploaded"]
        if found:
            return release, found[0]
        time.sleep(30)
    raise SystemExit(f"release {tag} has no zip after 20 minutes")


def block(tag, rows, zip_row, all_match):
    run = f"{os.environ.get('GITHUB_SERVER_URL', 'https://github.com')}/{os.environ['GITHUB_REPOSITORY']}/actions/runs/{os.environ.get('GITHUB_RUN_ID', '')}"
    sha = os.environ.get("GITHUB_SHA", "")[:10]
    verdict = "all program files match the release zip" if all_match else "**the rebuild does NOT match the release zip**"
    lines = [f"**Checked by GitHub Actions** ([run]({run}))", "",
             f"- Rebuilt from `{tag}` (commit `{sha}`) on GitHub's servers: {verdict}",
             f"- Signed build proof for each file: `gh attestation verify <file> --repo {os.environ['GITHUB_REPOSITORY']}`", "",
             "| File | SHA-256 | Rebuild |", "|---|---|---|"]
    lines += [f"| `{name}` | `{digest}` | {match} |" for name, digest, match in rows + [zip_row]]
    return "\n".join(lines)


def verify(tag, dist):
    built = stage_files(dist)
    release, asset = wait_for_zip(tag)
    zip_data = call(asset["url"], os.environ["GITHUB_TOKEN"], headers={"Accept": "application/octet-stream"}, raw=True)
    published = zip_files(zip_data)
    zip_digest = hashlib.sha256(zip_data).hexdigest()
    if "SCANNED_DIGESTS" in os.environ:
        approved = json.loads(os.environ["SCANNED_DIGESTS"])
        if approved.get(asset["name"]) != "sha256:" + zip_digest:
            raise ValueError("Release ZIP differs from the shared scan")
    rows = []
    for name in sorted(set(built) | set(published)):
        match = "yes" if built.get(name) == published.get(name) else "NO" if name in built and name in published else "missing"
        rows.append((name, published.get(name) or built[name], match))
    matched = bool(rows) and all(row[2] == "yes" for row in rows)
    print(block(tag, rows, (asset["name"], zip_digest, "-"), matched))
    return 0 if matched else 1


def main(argv):
    if len(argv) == 2 and argv[0] == "stage":
        print("| File | SHA-256 |\n|---|---|\n" + "\n".join(f"| `{n}` | `{d}` |" for n, d in stage_files(argv[1]).items()))
        return 0
    if len(argv) == 3 and argv[0] == "verify" and re.fullmatch(r"v[\w.\-]+", argv[1]):
        return verify(argv[1], argv[2])
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
