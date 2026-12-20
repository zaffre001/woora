# woora in ComfyUI

Nodes that turn a finished illustration into a woora rig, without an agent:

- **Woora Low Memory (Mac)** goes between See-through's two model loaders and the nodes that use them. On a Mac it computes See-through's attention a few frames at a time, so that it does not run out of memory and swap. The result is the same. On other GPUs it only shows the steps as progress and lets Cancel work between them.
- **Woora Save PSD** takes the parts that [See-through](https://github.com/jtydhr88/ComfyUI-See-through) splits a picture into and saves them as a PSD of named layers, back to front. It puts the lashes, iris and white of each eye in order and splits the lashes into the upper lid and the lower lashes. Where the picture draws lashes or glasses over the fringe, a copy of them goes in front of the hair, so they close with the lid. It cleans up what See-through often gets wrong, such as long hair made up behind the body, a second eye in a profile and gaps along hems. Where a part can be seen, its colour comes from the picture, even through the soft edges of what lies in front of it; lashes and brows keep See-through's own, cleaner colours. The last layer is the picture without the figure, filled in.
- **Woora Auto Rig** measures the layers and writes `rig.json`: bones, hair chains, blink, gaze, head turns, breathing and an 8-second idle loop. Then `woora review` checks it and draws every control and clip into one picture. It stops if the check finds an error.
- **Woora Video** draws a clip of the rig to an mp4 beside it, as it looks in Unity.

The rig is a start, not a finished figure: open it with an agent, or by hand, to add clips, outfits and the rest. Its numbers follow [danmu](../danmu/rig.json), scaled by the height of the face.

## Install

1. Put woora into ComfyUI's `custom_nodes`, in one of these ways. The nodes run the `woora` from the copy they are in.
   - In ComfyUI-Manager, **Install via Git URL** with `https://github.com/zaffre001/woora`.
   - Or clone it there, and install what the nodes need into ComfyUI's Python:

     ```bash
     cd ComfyUI/custom_nodes
     git clone https://github.com/zaffre001/woora
     pip install -r woora/requirements.txt
     ```
   - Or, to keep a clone elsewhere, link this folder alone: `ln -s "$PWD/woora/comfyui" ComfyUI/custom_nodes/woora` (on Windows `mklink /J ComfyUI\custom_nodes\woora woora\comfyui`), or set `WOORA_HOME` to the clone.
2. woora builds itself with the .NET SDK, 8 or newer, if there is one (see the [README](../README.md#requirements)). Without it, the nodes download a prebuilt woora for your system once (Linux x64, Windows x64 or macOS) into `.build/bin`. Woora Video needs `ffmpeg`.
3. For Woora Save PSD, install [ComfyUI-See-through](https://github.com/jtydhr88/ComfyUI-See-through) too.
4. Restart ComfyUI and open a workflow:
   - [workflows/picture_to_rig.json](workflows/picture_to_rig.json): from a picture, through See-through, to a PSD, a rig and a video.
   - [workflows/psd_to_rig.json](workflows/psd_to_rig.json): from a PSD you already have.

On macOS 14 or later, Woora Save PSD also asks the system where the figure is, through a small Swift program that it compiles once (`figure.swift`), and adds to the layers what See-through left out of every part, such as a veil. On other systems this step is skipped.

## The layers

Each layer is found by its name, so name them as See-through names its parts (`front hair`, `back hair`, `face`, `irides`, `eyewhite`, `eyelash`, `topwear`...), or as woora's examples do (`hair front`, `iris L`, `lash upper R`, `body`...). A name may end in `L` or `R`; `R` is the left side of the screen. A layer named `background` stays still.

Everything is measured on the layers' alpha, so a PSD edited by hand can be rigged again. The rig goes beside the PSD, or under `output/woora/<name>/` for a PSD outside ComfyUI's output folder, and never overwrites an existing rig.
