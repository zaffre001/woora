"""How the ComfyUI nodes run woora, without ComfyUI: python3 tests/nodes.py. Needs only Python, and what builds woora."""
import hashlib
import importlib.util
import io
import os
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.realpath(__file__))
ROOT = os.path.dirname(HERE)
os.environ.pop("WOORA_HOME", None)
spec = importlib.util.spec_from_file_location("program", os.path.join(ROOT, "comfyui", "program.py"))
program = importlib.util.module_from_spec(spec)
spec.loader.exec_module(program)
failed = 0


def ok(what, good, more=""):
    global failed
    failed += not good
    print(("ok   " if good else "FAIL ") + what + ("" if good else f": {more}"))


def error(f):
    try:
        f()
    except RuntimeError as e:
        return str(e)
    return ""


rig = os.path.join(ROOT, "examples", "bear", "rig.json")
with tempfile.TemporaryDirectory() as folder:
    os.chdir(folder)
    ok("woora runs and reports", "clips" in program.run("info", rig))
    out = os.path.join(folder, "a & b.png")
    program.run("view", rig, "--clip", "flex", "-o", out)
    ok("a file name with & is one argument", os.path.isfile(out))
    # what a workflow or a rig of someone else could hold
    for name in ('x"&echo hit>mark.txt&rem "', "x & echo hit>mark.txt", "x; echo hit>mark.txt", "$(echo hit>mark.txt)", "`echo hit>mark.txt`", "%PATH%", "x\necho hit>mark.txt"):
        said = error(lambda: program.run("view", rig, "--clip", name, "-o", os.path.join(folder, "v.png")))
        ok(f"the name of a clip is not run: {name!r}", said and not os.path.exists("mark.txt"), said or "no error")
        if os.path.exists("mark.txt"):
            os.remove("mark.txt")
    if os.name == "nt":  # why the nodes do not use the script
        subprocess.run([os.path.join(ROOT, "woora.cmd"), "view", rig, "--clip", 'x"&echo hit>mark.txt&rem "'], capture_output=True)
        print("     through woora.cmd the same name " + ("is run" if os.path.exists("mark.txt") else "is not run either"))

    # the program of the release, when there is no SDK
    home = os.path.join(folder, "home")
    os.makedirs(os.path.join(home, "unity"))
    with open(os.path.join(home, "unity", "package.json"), "w") as f:
        f.write('{"version": "9.9.9"}')
    data, asked = b"not what was released", []
    program.urllib.request.urlopen = lambda url, timeout: asked.append(url) or io.BytesIO(data)
    program.platform.system, program.platform.machine = lambda: "Linux", lambda: "x86_64"
    sums = os.path.join(folder, "woora.sha256")
    with open(sums, "w") as f:
        f.write(f"{hashlib.sha256(b'the release').hexdigest()}  woora-linux-x64.zip\n")
    read = program.expected
    program.expected = lambda archive: read(archive, sums)
    said = error(lambda: program.prebuilt(home, fetch=True))
    ok("a download with another checksum is refused", "SHA-256" in said and asked == [f"{program.RELEASES}/v9.9.9/woora-linux-x64.zip"], said)
    ok("and nothing of it is kept", not os.path.exists(os.path.join(home, ".build")))
    ok("a file that is not in the list is refused", "does not name" in error(lambda: read("woora-win-x64.zip", sums)))
    ok("a clone has no list", read("woora-linux-x64.zip", os.path.join(folder, "none")) is None)
    os.chdir(HERE)
print("all good" if not failed else f"{failed} failed")
sys.exit(failed > 0)
