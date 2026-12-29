"""Runs woora for the nodes: the one beside this folder, or in WOORA_HOME.

What a node passes on may come from a workflow or a picture of someone else, such as the name of a clip. So it goes to the program as
one argument each and never through a shell. On Windows that also rules out woora.cmd: cmd.exe reads the arguments of a script
again, and a clip named `a" & calc & "` would start calc.
"""
import hashlib
import io
import json
import os
import platform
import shutil
import stat
import subprocess
import urllib.request
import zipfile

HERE = os.path.dirname(os.path.realpath(__file__))
RELEASES = "https://github.com/zaffre001/woora/releases/download"
SYSTEMS = {("Linux", "x86_64"): "linux-x64", ("Windows", "AMD64"): "win-x64", ("Darwin", "arm64"): "osx-arm64", ("Darwin", "x86_64"): "osx-x64"}
SDK = "the .NET SDK 8 or newer, https://dotnet.microsoft.com/download"


def expected(archive, sums=os.path.join(HERE, "woora.sha256")):
    """The SHA-256 of a file of the release. The nodes in the Comfy Registry carry them (release.yml writes them); a clone does not."""
    if not os.path.isfile(sums):
        return None
    with open(sums, encoding="utf-8") as f:
        for line in f:
            value, _, name = line.strip().partition("  ")
            if name == archive:
                return value
    raise RuntimeError(f"{sums} does not name {archive}")


def prebuilt(home, fetch):
    """The woora built ahead of time in home/.build/bin, if it is of this version. With fetch, downloads it from the release first."""
    folder = os.path.join(home, ".build", "bin")
    exe, stamp = os.path.join(folder, "woora.exe" if os.name == "nt" else "woora"), os.path.join(folder, "version")
    try:
        with open(os.path.join(home, "unity", "package.json"), encoding="utf-8") as f:
            version = json.load(f)["version"]
    except (OSError, ValueError, KeyError):
        return None  # not a whole clone of woora: there is no release to match
    if os.path.isfile(exe) and os.path.isfile(stamp):
        with open(stamp) as f:
            if f.read().strip() == version:
                return exe
    if os.path.isfile(exe):
        os.remove(exe)  # of another version: the script woora must not run it
    if not fetch:
        return None
    system = SYSTEMS.get((platform.system(), platform.machine()))
    if not system:
        raise RuntimeError(f"no woora is built ahead of time for {platform.system()} on {platform.machine()}: install {SDK}")
    archive = f"woora-{system}.zip"
    url, want = f"{RELEASES}/v{version}/{archive}", expected(archive)
    print(f"[woora] no .NET SDK: fetching {url}")
    try:
        with urllib.request.urlopen(url, timeout=120) as r:
            data = r.read()
    except OSError as e:
        raise RuntimeError(f"could not fetch {url} ({e}). Install {SDK} instead")
    if want and hashlib.sha256(data).hexdigest() != want:
        raise RuntimeError(f"{url} is not the file that was released: its SHA-256 differs. Nothing was installed")
    os.makedirs(folder, exist_ok=True)
    with zipfile.ZipFile(io.BytesIO(data)) as z, open(exe, "wb") as f:
        f.write(z.read(os.path.basename(exe)))
    os.chmod(exe, os.stat(exe).st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)
    with open(stamp, "w") as f:
        f.write(version)
    return exe


def windows(home):
    """The program and its first arguments on Windows: built by the .NET SDK if there is one, or else that of the release."""
    dotnet = shutil.which("dotnet")
    if dotnet:
        sdks = subprocess.run([dotnet, "--list-sdks"], capture_output=True, text=True).stdout.split("\n")
        if any(s.split(".")[0].isdigit() and int(s.split(".")[0]) >= 8 for s in sdks):
            built = subprocess.run([dotnet, "build", os.path.join(home, "cli", "woora.csproj"), "-c", "Release", "-v", "quiet", "-nologo"], capture_output=True, text=True, errors="replace")
            if built.returncode:
                raise RuntimeError(f"woora could not be built: {(built.stdout + built.stderr)[-1500:]}")
            return [dotnet, os.path.join(home, ".build", "sdk", "woora.dll")]
    exe = prebuilt(home, fetch=True)
    if not exe:
        raise RuntimeError(f"{home} is not a whole copy of woora: install {SDK}")
    return [exe]


def run(*args):
    """Runs a woora command and returns its JSON report."""
    home = os.environ.get("WOORA_HOME") or os.path.dirname(HERE)
    script = os.path.join(home, "woora")
    if not os.path.isfile(script):
        raise RuntimeError(f"woora is not at {home}. Link this folder from inside a clone of https://github.com/zaffre001/woora, or set WOORA_HOME")
    if os.name == "nt":
        command = windows(home)
    else:
        prebuilt(home, fetch=False)
        command = ["bash", script]  # bash: an unpacked zip may have lost the script's x bit. The script passes each argument on as it is
    env = dict(os.environ, PATH=os.environ.get("PATH", "") + os.pathsep + "/opt/homebrew/bin" + os.pathsep + "/usr/local/bin")
    for attempt in (0, 1):
        done = subprocess.run([*command, *map(str, args)], capture_output=True, text=True, encoding="utf-8", env=env)
        try:
            report = json.loads(done.stdout)
        except ValueError:
            report = {}
        if attempt or not str(report.get("error", "")).startswith("no C# compiler found"):
            break
        prebuilt(home, fetch=True)
    if done.returncode and not report.get("issues"):
        raise RuntimeError(f"woora {args[0]} failed: {report.get('error') or (done.stdout + done.stderr)[-1500:]}")
    return report
