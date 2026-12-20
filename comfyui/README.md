# woora in ComfyUI

Two nodes that turn a layered PSD into a woora rig, without an agent:

- **Woora Auto Rig** measures the layers and writes `rig.json`: bones, hair chains, blink, gaze, head turns, breathing and an 8-second idle loop. Then `woora review` checks it and draws every control and clip into one picture. It stops if the check finds an error.
- **Woora Video** draws a clip of the rig to an mp4 beside it, as it looks in Unity.

The rig is a start, not a finished figure: open it with an agent, or by hand, to add clips, outfits and the rest. Its numbers follow [danmu](../danmu/rig.json), scaled by the height of the face.

## Install

1. Clone woora and link this folder into ComfyUI's `custom_nodes`. The nodes run the `woora` of the clone they are in.

   ```bash
   git clone https://github.com/zaffre001/woora
   ln -s "$PWD/woora/comfyui" ComfyUI/custom_nodes/woora
   ```

   On Windows, `mklink /J ComfyUI\custom_nodes\woora woora\comfyui`. To keep woora elsewhere, set `WOORA_HOME` to its folder.
2. Install what the nodes need into ComfyUI's Python: `pip install -r woora/comfyui/requirements.txt`. woora itself needs the .NET SDK (see the [README](../README.md#requirements)), and Woora Video needs `ffmpeg`.
3. Restart ComfyUI and open [workflows/psd_to_rig.json](workflows/psd_to_rig.json).

## The layers

Each layer is found by its name, so name them as [See-through](https://github.com/jtydhr88/ComfyUI-See-through) names the parts it splits a picture into (`front hair`, `back hair`, `face`, `irides`, `eyewhite`, `eyelash`, `topwear`...), or as woora's examples do (`hair front`, `iris L`, `lash upper R`, `body`...). A name may end in `L` or `R`; `R` is the left side of the screen. A layer named `background` stays still.

Everything is measured on the layers' alpha, so a PSD edited by hand can be rigged again. The rig goes beside the PSD, or under `output/woora/<name>/` for a PSD outside ComfyUI's output folder, and never over a rig that is there already.
