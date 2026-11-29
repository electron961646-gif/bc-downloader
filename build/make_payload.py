"""Builds setup/payload.zip for the installer: the app, README, browser extensions and the latest
official yt-dlp, FFmpeg and Deno, each checked against its publisher's SHA-256 before use.
Usage: python build/make_payload.py <path to AZDownloader.exe> <output payload.zip>"""
import hashlib, io, os, re, shutil, subprocess, sys, tempfile, urllib.request, zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
UA = {"User-Agent": "A-Z Downloader release build"}


def get(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=600) as r:
        return r.read()


def expected_sha(listing, name):
    hashes = []
    for line in listing.decode("utf-8", "replace").splitlines():
        m = re.search(r"\b([0-9a-fA-F]{64})\b", line)
        if not m:
            continue
        hashes.append(m.group(1).lower())
        if line[m.end():].strip().lstrip("*") == name:
            return m.group(1).lower()
    return hashes[0] if len(set(hashes)) == 1 else None


def verified(url, sums_url, name):
    data = get(url)
    want = expected_sha(get(sums_url), name)
    have = hashlib.sha256(data).hexdigest()
    if not want or want != have:
        sys.exit(f"Checksum mismatch for {name}: expected {want}, got {have}")
    print(f"ok  {name}  {have}")
    return data


def version(cmd):
    try:
        out = subprocess.run(cmd, capture_output=True, text=True, timeout=60).stdout.strip().splitlines()[0]
        return out
    except Exception:
        return "latest (build time)"


def main(app_exe, out_zip):
    work = tempfile.mkdtemp()
    tools = os.path.join(work, "tools")
    os.makedirs(tools)
    shutil.copy(app_exe, os.path.join(work, "AZDownloader.exe"))
    shutil.copy(os.path.join(ROOT, "README.md"), work)
    for browser in ("chrome", "firefox"):
        shutil.copytree(os.path.join(ROOT, "extension", browser), os.path.join(work, "extension", browser))
    with zipfile.ZipFile(os.path.join(work, "extension", "azdownloader-firefox.xpi"), "w", zipfile.ZIP_DEFLATED) as xpi:
        base = os.path.join(work, "extension", "firefox")
        for r, _, fs in os.walk(base):
            for f in sorted(fs):
                xpi.write(os.path.join(r, f), os.path.relpath(os.path.join(r, f), base).replace(os.sep, "/"))

    yt = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/"
    open(os.path.join(tools, "yt-dlp.exe"), "wb").write(verified(yt + "yt-dlp.exe", yt + "SHA2-256SUMS", "yt-dlp.exe"))

    ff = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/"
    name = "ffmpeg-master-latest-win64-gpl.zip"
    with zipfile.ZipFile(io.BytesIO(verified(ff + name, ff + "checksums.sha256", name))) as z:
        for wanted in ("ffmpeg.exe", "ffprobe.exe"):
            entry = next(n for n in z.namelist() if n.lower().endswith("/" + wanted))
            open(os.path.join(tools, wanted), "wb").write(z.read(entry))

    dn = "https://github.com/denoland/deno/releases/latest/download/"
    name = "deno-x86_64-pc-windows-msvc.zip"
    with zipfile.ZipFile(io.BytesIO(verified(dn + name, dn + name + ".sha256sum", name))) as z:
        open(os.path.join(tools, "deno.exe"), "wb").write(z.read("deno.exe"))

    notices_dir = os.path.join(ROOT, "setup", "notices")
    shutil.copy(os.path.join(notices_dir, "GPL-3.0.txt"), tools)
    notices = open(os.path.join(notices_dir, "THIRD-PARTY-NOTICES.txt"), encoding="utf-8").read()
    versions = [
        version([os.path.join(tools, "ffmpeg.exe"), "-version"]).replace("ffmpeg version ", "").split(" ")[0],
        version([os.path.join(tools, "yt-dlp.exe"), "--version"]),
        version([os.path.join(tools, "deno.exe"), "--version"]).replace("deno ", "").split(" ")[0],
    ]
    parts = re.split(r"(  Version:  [^\n]*)", notices)
    i = 0
    for k, p in enumerate(parts):
        if p.startswith("  Version:  ") and i < len(versions):
            parts[k] = "  Version:  " + versions[i]
            i += 1
    open(os.path.join(tools, "THIRD-PARTY-NOTICES.txt"), "w", encoding="utf-8", newline="\r\n").write("".join(parts))

    order = ["AZDownloader.exe", "README.md"]
    files = []
    for r, _, fs in os.walk(work):
        for f in fs:
            files.append(os.path.relpath(os.path.join(r, f), work).replace(os.sep, "/"))
    files = order + sorted(f for f in files if f not in order)
    with zipfile.ZipFile(out_zip, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for f in files:
            z.write(os.path.join(work, f), f)
    print(f"payload: {len(files)} files -> {out_zip} ({os.path.getsize(out_zip) // 1048576} MB)")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
