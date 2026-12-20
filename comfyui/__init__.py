"""ComfyUI nodes for woora: a finished illustration, split into parts by See-through -> a PSD with named layers -> rig.json
with hair physics, blink, gaze, head turns and an idle loop, checked by woora -> a video of it.

Put the whole of woora, or this folder (or a link to it), in ComfyUI's custom_nodes. It runs the woora beside it, or the one in
WOORA_HOME. Without a .NET SDK (or Unity) to build woora with, it fetches once the woora built for this system from the release
of this version.
"""
import io
import json
import os
import platform
import re
import stat
import subprocess
import urllib.request
import zipfile

import numpy as np
import torch
from PIL import Image

import comfy.model_management
import comfy.utils
import folder_paths
from comfy_api.latest import InputImpl

from . import layers, psd, rigger

CATEGORY = "Woora"


RELEASES = "https://github.com/zaffre001/woora/releases/download"
SYSTEMS = {("Linux", "x86_64"): "linux-x64", ("Windows", "AMD64"): "win-x64", ("Darwin", "arm64"): "osx-arm64", ("Darwin", "x86_64"): "osx-x64"}


def prebuilt(home, fetch):
    """The woora built ahead of time in home/.build/bin, if it is of this version. With fetch, downloads it from the release first.
    The scripts woora and woora.cmd run it when there is nothing to build woora with."""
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
        os.remove(exe)  # of another version: the scripts must not run it
    if not fetch:
        return None
    system = SYSTEMS.get((platform.system(), platform.machine()))
    if not system:
        raise RuntimeError(f"no woora is built ahead of time for {platform.system()} on {platform.machine()}: install the .NET SDK 8 or newer, https://dotnet.microsoft.com/download")
    url = f"{RELEASES}/v{version}/woora-{system}.zip"
    print(f"[woora] no .NET SDK: fetching {url}")
    try:
        with urllib.request.urlopen(url, timeout=120) as r:
            data = r.read()
    except OSError as e:
        raise RuntimeError(f"could not fetch {url} ({e}). Install the .NET SDK 8 or newer instead, https://dotnet.microsoft.com/download")
    os.makedirs(folder, exist_ok=True)
    with zipfile.ZipFile(io.BytesIO(data)) as z, open(exe, "wb") as f:
        f.write(z.read(os.path.basename(exe)))
    os.chmod(exe, os.stat(exe).st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)
    with open(stamp, "w") as f:
        f.write(version)
    return exe


def run(*args):
    """Runs a woora command and returns its JSON report."""
    here = os.path.dirname(os.path.realpath(__file__))
    home = os.environ.get("WOORA_HOME") or os.path.dirname(here)
    script = os.path.join(home, "woora.cmd" if os.name == "nt" else "woora")
    if not os.path.isfile(script):
        raise RuntimeError(f"woora is not at {home}. Link this folder from inside a clone of https://github.com/zaffre001/woora, or set WOORA_HOME")
    command = [script] if os.name == "nt" else ["bash", script]  # bash: an unpacked zip may have lost the script's x bit
    env = dict(os.environ, PATH=os.environ.get("PATH", "") + os.pathsep + "/opt/homebrew/bin" + os.pathsep + "/usr/local/bin")
    prebuilt(home, fetch=False)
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


def picture(path):
    return torch.from_numpy(np.asarray(Image.open(path).convert("RGB"), np.float32) / 255)[None]


def shown(path, animated=False):
    """What a node returns to show a file of the output folder on itself."""
    folder, name = os.path.split(os.path.relpath(path, folder_paths.get_output_directory()))
    ui = {"images": [{"filename": name, "subfolder": folder, "type": "output"}]}
    return {**ui, "animated": (True,)} if animated else ui


def inside(path):
    out = os.path.realpath(folder_paths.get_output_directory())
    return os.path.commonpath([os.path.realpath(path), out]) == out


def given(path):
    return path.strip().strip('"') if isinstance(path, str) else ""


def report_steps(pipeline, passes):
    """Shows the sampling steps of a See-through pipeline as progress, and lets Cancel work between them."""
    scheduler = getattr(pipeline, "scheduler", None)
    if scheduler is None or getattr(scheduler, "_woora_progress", False):
        return
    step, state = scheduler.step, {"bar": None, "n": 0, "total": 0}

    def wrapped(*args, **kwargs):
        comfy.model_management.throw_exception_if_processing_interrupted()
        out = step(*args, **kwargs)
        total = passes * (getattr(scheduler, "num_inference_steps", None) or 1)
        if state["bar"] is None or state["n"] >= state["total"] or state["total"] != total:
            state.update(bar=comfy.utils.ProgressBar(total), n=0, total=total)
        state["n"] += 1
        state["bar"].update_absolute(state["n"])
        return out

    scheduler.step = wrapped
    scheduler._woora_progress = True


class WooraLowMemory:
    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "layerdiff_model": ("SEETHROUGH_LAYERDIFF_MODEL", {"tooltip": "The output of SeeThrough Load LayerDiff Model"}),
            "depth_model": ("SEETHROUGH_DEPTH_MODEL", {"tooltip": "The output of SeeThrough Load Depth Model"}),
        }}

    RETURN_TYPES = ("SEETHROUGH_LAYERDIFF_MODEL", "SEETHROUGH_DEPTH_MODEL")
    RETURN_NAMES = ("layerdiff_model", "depth_model")
    FUNCTION = "patch"
    CATEGORY = CATEGORY
    DESCRIPTION = ("On a Mac (MPS), computes See-through's attention a few frames at a time, so that it does not run out of memory "
                   "and swap. The result is the same. On other GPUs it only shows the steps as progress and lets Cancel work between them.")

    def patch(self, layerdiff_model, depth_model):
        if comfy.model_management.get_torch_device().type == "mps":
            from . import lowmem  # needs diffusers, which comes with See-through
            lowmem.apply(layerdiff_model)
            lowmem.apply(depth_model)
        report_steps(layerdiff_model, 2)  # one pass for the body, one for the head
        return (layerdiff_model, depth_model)


class WooraSavePSD:
    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "parts": ("SEETHROUGH_PARTS", {"tooltip": "The parts output of SeeThrough Post Process"}),
            "image": ("IMAGE", {"tooltip": "The picture that was split. Where a part can be seen, its own pixels are used."}),
            "name": ("STRING", {"default": "figure", "tooltip": "The name of the folder to make under output/woora"}),
            "background": ("BOOLEAN", {"default": True, "tooltip": "Put the picture without the figure, filled in, as the last layer"}),
        }}

    RETURN_TYPES = ("STRING", "IMAGE")
    RETURN_NAMES = ("psd_path", "preview")
    FUNCTION = "save"
    CATEGORY = CATEGORY
    OUTPUT_NODE = True
    DESCRIPTION = "Saves See-through's parts as a PSD of named layers, in a new folder each time, so nothing is written over."

    def save(self, parts, image, name, background):
        name = re.sub(r'[<>:"/\\|?*.\x00-\x1f]', "_", name).strip() or "figure"
        root = os.path.join(folder_paths.get_output_directory(), "woora")
        n = 1
        while os.path.exists(os.path.join(root, f"{name}_{n:03}")):
            n += 1
        stack, flat = layers.build(parts, image[0, ..., :3].cpu().float().numpy(), background)
        folder = os.path.join(root, f"{name}_{n:03}")
        os.makedirs(folder)
        h, w = flat.shape[:2]
        path = os.path.join(folder, f"{name}.psd")
        psd.write(path, w, h, stack, np.rint(flat * 255).astype(np.uint8))
        return (path, torch.from_numpy(flat.astype(np.float32))[None])


class WooraAutoRig:
    @classmethod
    def INPUT_TYPES(cls):
        amount = {"default": 1.0, "min": 0.0, "max": 2.0, "step": 0.05}
        return {"required": {
            "psd_path": ("STRING", {"default": "", "tooltip": "What Woora Save PSD gives, or a PSD whose layers have the names of See-through's parts or of woora's examples"}),
            "motion": ("FLOAT", {**amount, "tooltip": "How much the idle clip moves. At 0 only the eyes and the hair move."}),
            "wind": ("FLOAT", {**amount, "tooltip": "How hard the wind of the idle clip blows"}),
            "hair_feel": (["auto", "silky", "light silky", "long heavy silky", "stiff", "bouncy", "loose", "calm"],
                          {"default": "auto", "tooltip": "How the hair moves (woora's feel). auto goes by its length."}),
        }}

    RETURN_TYPES = ("STRING", "IMAGE", "STRING")
    RETURN_NAMES = ("rig_path", "review", "report")
    FUNCTION = "rig"
    CATEGORY = CATEGORY
    OUTPUT_NODE = True
    DESCRIPTION = ("Measures the layers of a PSD and writes a woora rig.json: bones, hair physics, blink, gaze, head turns, breathing and idle. "
                   "Stops if woora check finds errors.")

    @classmethod
    def IS_CHANGED(cls, psd_path, **_):
        path = given(psd_path)
        return os.path.getmtime(path) if os.path.isfile(path) else float("nan")  # a PSD saved again is rigged again

    def rig(self, psd_path, motion, wind, hair_feel):
        source = os.path.abspath(os.path.expanduser(given(psd_path)))
        if not os.path.isfile(source):
            raise FileNotFoundError(f"no PSD at {source}")
        folder = os.path.dirname(source)
        if not inside(folder):  # a PSD from elsewhere: results still go to the output folder
            folder = os.path.join(folder_paths.get_output_directory(), "woora", os.path.splitext(os.path.basename(source))[0])
        base, n = folder, 2
        while os.path.exists(os.path.join(folder, "rig.json")):  # never over a rig that may have been edited
            folder, n = os.path.join(base, f"rig_{n}"), n + 1
        imported = run("import", source, "-o", folder)
        path = os.path.join(folder, "rig.json")
        try:
            with open(path, encoding="utf-8") as f:
                starter = json.load(f)
            made, notes = rigger.build(starter, os.path.join(folder, starter["images"]), motion, wind, hair_feel)
        except Exception:
            os.remove(path)  # the bare starter rig is not a result
            raise
        with open(path, "w", encoding="utf-8") as f:
            f.write(rigger.dump(made))
        review = os.path.join(folder, "review.png")
        report = run("review", path, "-o", review)
        issues = [i for i in report.get("issues", []) if i["at"] != "layers.background"]  # that one never moves
        lines = [path, f"{len(made['bones'])} bones, {len(made.get('chains', {}))} chains, {len(made['layers'])} layers"]
        lines += [f"- {n}" for n in notes]
        lines += [f"- not taken over from the PSD: {x}" for x in imported.get("lost", []) + imported.get("blendModesLost", [])]
        lines += [f"- [{i['level']}] {i['at']}: {i['message']}" for i in issues]
        text = "\n".join(lines)
        if any(i["level"] == "error" for i in issues):
            raise RuntimeError("woora check found errors\n" + text)
        return {"ui": shown(review), "result": (path, picture(review), text)}


class WooraVideo:
    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "rig_path": ("STRING", {"default": "", "tooltip": "What Woora Auto Rig gives, or the path of a rig.json"}),
            "clip": ("STRING", {"default": "idle"}),
            "fps": ("INT", {"default": 30, "min": 8, "max": 60}),
            "loops": ("INT", {"default": 1, "min": 1, "max": 10}),
        }}

    RETURN_TYPES = ("VIDEO",)
    FUNCTION = "render"
    CATEGORY = CATEGORY
    OUTPUT_NODE = True
    DESCRIPTION = "Draws a clip with woora's renderer and saves it as an mp4 beside rig.json. It looks as it does in Unity. Needs ffmpeg."

    @classmethod
    def IS_CHANGED(cls, rig_path, **_):
        path = given(rig_path)
        return os.path.getmtime(path) if os.path.isfile(path) else float("nan")

    def render(self, rig_path, clip, fps, loops):
        rig = os.path.abspath(os.path.expanduser(given(rig_path)))
        path = os.path.join(os.path.dirname(rig), f"{clip}.mp4")
        with open(rig, encoding="utf-8") as f:
            width = int(re.search(r'"canvas"\s*:\s*\[\s*(\d+)', f.read()).group(1))
        run("video", rig, "--clip", clip, "--fps", fps, "--loops", loops, "--size", width, "-o", path)
        ui = shown(path, animated=True) if inside(path) else {}
        return {"ui": ui, "result": (InputImpl.VideoFromFile(path),)}


NODE_CLASS_MAPPINGS = {"WooraLowMemory": WooraLowMemory, "WooraSavePSD": WooraSavePSD, "WooraAutoRig": WooraAutoRig, "WooraVideo": WooraVideo}
NODE_DISPLAY_NAME_MAPPINGS = {"WooraLowMemory": "Woora Low Memory (Mac)", "WooraSavePSD": "Woora Save PSD", "WooraAutoRig": "Woora Auto Rig",
                              "WooraVideo": "Woora Video"}
