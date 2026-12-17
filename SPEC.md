# woora specification v1

English | [한국어](SPEC.ko.md)

A runtime that moves a layered 2D picture with bones. Its purpose is to let **an agent rig with nothing but a text file and commands, and check the result in images and numbers**. There is no editor for people.

## 1. Principles

1. **A rig is one text file.** `rig.json` holds the bones, how layers are bound, the physics and the clips.
2. **Coordinates are pixels of the original picture.** The top left is (0,0) and y grows downward. Use coordinates as you read them off the picture.
3. **You never write vertices or weights.** The mesh comes from the alpha, the weights from where the bones are.
4. **Every channel is the original picture at 0.** Scale 0.01 is 1% larger; alpha -1 is hidden.
5. **Loops close by construction.** Waves only take whole cycles, keys are interpolated periodically, and physics runs ahead until it has settled.
6. **There is one core.** The headless renderer and Unity use the same C# source. The core does not depend on `UnityEngine`.
7. **Results are deterministic.** Physics runs at a fixed 120 Hz, and the same input gives the same output. Between operating systems, the last digits of sines and cosines can differ, which shifts a few pixels by an invisible amount.
8. **Errors say how to fix them.** They give the place (a JSON path), the reason and similar names. An unknown key is an error, not ignored.

## 2. File format

```jsonc
{
  "woora": 1,
  "canvas": [1280, 1280],
  "images": "layers",            // folder, relative to this file
  "bones": {...}, "helpers": {...}, "chains": {...}, "layers": [...],
  "ik": {...}, "skins": {...},
  "warps": {...}, "controls": {...}, "clips": {...}
}
```

Bones, helpers, chains, warps, controls and IK share one set of names, so no two may be the same. Layers have their own, so a `neck` bone and a `neck` layer can exist together. Names cannot contain a dot (`.`).

### 2.1 bones: bones you move yourself

```jsonc
"head": {
  "parent": "neck",              // none: top level
  "at": [640, 560],              // pivot
  "tip": [640, 200],             // optional: for drawing and for length
  "volume": { "center": [640, 350], "radius": [230, 290, 190] },  // optional
  "depth": 0                     // optional: depth inside the parent's volume (see 2.3)
}
```

**volume** treats a head or torso as a rounded solid. With `turn` (left and right) and `nod` (up and down), each vertex is pushed by a different amount depending on its depth, so the head seems to turn. No drawings per angle and no key forms are needed.

| Channel | Unit | + direction |
|---|---|---|
| `rot` | degrees | clockwise |
| `x`, `y` | pixels | right, down |
| `sx`, `sy` | added scale | larger |
| `turn`, `nod` | degrees | looks to the right of the screen, down (only with a volume) |

### 2.2 chains: bones moved by physics

For hair, ribbons and cords. Draw a line from root to tip and it is divided into bones.

```jsonc
"lockR": {
  "parent": "head",
  "path": [[430,560],[440,700],[410,860]],
  "bones": 5,                    // default 4
  "depth": 20,
  "spring": {
    "freq": 1.2,                 // natural frequency at the root (Hz). Higher is stiffer
    "soft": 0.6,                 // freq at the tip = freq × soft
    "damping": 0.35,             // 0 swings on, 1 stops at once
    "hang": 0.6,                 // 1 hangs down even when the head tilts, 0 follows the head as it is
    "swing": 1.0,                // how far it lags when the parent moves
    "wind": 4,                   // degrees the tip bends at wind 1
    "gravity": 0,                // degrees the tip bends down at gravity 1. -90 to 90, default 0
    "stretch": 0,                // how much it lengthens and shortens when the root moves along a link. 0 to 1, default 0
    "limit": 0                   // motion faster than this (px/s) is felt as this fast. Default 0: no limit
  }
}
```

The bones are named `lockR_1` to `lockR_5`. Bend one link with `lockR_2.rot`. The other channels apply to the whole chain.

| Channel | Unit | Meaning |
|---|---|---|
| `lockR.rot` | degrees | bends the whole chain. + is clockwise |
| `lockR.mix` | -1 to 0 | at -1 it follows the parent without physics (`rot` still applies). Physics keeps running behind it, so coming back is continuous |
| `lockR.freq`, `.swing`, `.wind` | added scale | rig value × (1 + v). Never negative; `freq` goes no lower than 0.05 times |
| `lockR.damping` | added value | added to the rig value. Never below 0 |

- **gravity** is a global channel with a fixed name. 0 is the picture as drawn, +1 heavier, -1 floating. A link that already hangs down is not turned but lengthened by `stretch`. Like `wind`, the name cannot be used for anything else.
- The length changed by **stretch** stays between -30% and +50%. It lengthens when the root is jerked up and shortens when the rise stops. When a fall stops, inertia first lengthens it, then it shortens.

### 2.3 layers: from back to front

```jsonc
{ "name": "hair side R", "image": "hair_side_R.png", "at": [402, 540],
  "bind": { "base": "head", "chains": ["lockR"], "fade": 80 },
  "depth": 25,                   // or { "offset": -40, "dome": -0.5 }
  "mesh": 24,                    // grid spacing (px). Automatic when left out
  "clip": "eyewhite R" }         // shown only inside this layer's alpha
```

- **bind** has four forms.
  - `"head"`: fixed to one bone.
  - `base` + `chains`: follows base up to the root of the chain, then passes over to the chain across `fade` pixels. With several chains, the nearer one counts for more.
  - `base` + `limb`: divides an arm or leg drawn as one picture at its joints. `{"base": "upper", "limb": ["elbow", "lower"], "fade": 50}`. At each joint it passes to the next bone across `fade` pixels. About 0.8 times the thickness of the arm works well; wider than the arm, it bends like a rubber hose instead of a joint. The dividing line goes through the `tip` of the bone before, or through the `at` of the next bone if there is no `tip`. **For a joint that bends only one way, put `tip` in the middle of the arm, and the `at` of the next bone and of the helper on the inner edge of the fold.** With `at` in the middle, the inside passes through itself in a deep fold and a gap opens. A helper with `bend` (2.9) joins the folded inside with a curve. Write the helper right before the bone it passes to; it takes the middle of that joint. The last bone needs a `tip`. Cannot be used with `chains`.
  - `base` + `zones`: `{"shoulderR": [x, y, rx, ry]}`. The centre of the ellipse follows that bone, the outside follows base. With `limb`, it is laid on top.
- **depth**: a single number is the distance in front (+) of or behind (-) the surface of the face. `dome` is how much it follows the curve of the surface: 1 is the front, 0 flat, -1 the back.

**When one mass of hair is cut into several layers**, give those layers exactly the same `bind` and `depth`. Weights depend only on position, so the cut does not open.

### 2.4 warps: from one curve to another

For eyelids and mouths. Value 0 is the original shape, 1 the `to` shape.

```jsonc
"lidR": {
  "from": [[444,395],[490,372],[560,400]],   // the upper eyelid as drawn
  "to":   [[444,430],[490,437],[560,425]],   // the same line when closed
  "hold": [[444,432],[490,440],[560,428]],   // a line that does not move
  "follow": ["lash upper R"],                // move with the line
  "squash": ["eyewhite R"],                  // pressed together between from and hold
  "thin": 0.6                                // change in thickness of the follow layers
}
```

The iris shows only inside the white of the eye through `clip`, so the eyelid covers it as it comes down. Open and closed eyes are never cross-faded.

### 2.5 controls: one handle for several channels

```jsonc
"blink": { "range": [0, 1], "drive": { "lidR": 1, "lidL": 1 } }
```

Game code and clips only need to know this name. The value is limited to `range`.

### 2.6 clips: motion

```jsonc
"idle": {
  "length": 6, "loop": true,
  "wind": { "travel": 0.6 },     // seconds the wind takes to cross the screen
  "tracks": {
    "breath": { "wave": [[1, 2, 0]] },                   // [amplitude, cycles in the length, phase 0 to 1]
    "head.turn": { "noise": { "amp": 5, "cycles": [1, 3], "seed": 7 } },
    "head.rot": { "keys": [[0, -2], [2.5, 2, "smooth"], [4, 0]] },
    "blink": { "pulse": { "at": [1.6, 4.4], "shape": [[0,0],[0.07,1],[0.11,1],[0.24,0]] } },
    "wind": { "base": 0.2, "wave": [[0.5, 1, 0]] }
  }
}
```

`base`, `wave`, `noise`, `keys` and `pulse` in one track are added together. `delay` (seconds) shifts the whole track later. Keys interpolate as `smooth` (default, no overshoot), `linear` or `step`. A track targets a control, a channel (`head.rot`), a warp (`lidR`), a layer's alpha (`mouth.alpha`), a chain channel (`lockR.mix`), `wind` or `gravity`.

### 2.7 ik: limbs that reach for a target

```jsonc
"legR": {
  "bones": ["thighR", "shinR"],  // one or two. The second is a child of the first
  "target": "footR",             // the end reaches this bone's pivot
  "bend": 1,                     // optional. 1: the second bone folds clockwise (for a hanging leg, the knee goes right on the screen). Left out: the way it is bent in the picture
  "soft": 12,                    // optional. Straightens slowly over the last pixels so the knee does not snap
  "mix": 1                       // optional. 0 off, 1 follows fully
}
```

- The end point is **where the target was in the original picture**. That place is taken as attached to the last bone, so as long as the target does not move, you always get the original picture.
- If the limb is almost straight in the picture, `check` warns. Move the joint a little toward the side it should bend. A `bend` against the picture is an error.
- `soft` cannot exceed the length left until the limb is straight in the picture. Just before it is straight, the end lags slightly behind the target.
- The target must not be a descendant of the limb. To keep a foot on the ground, put the target under `root` and the body elsewhere: the body moves, the foot stays.
- Move the target bone with `x` and `y`. The channel `legR.mix` is added to the rig's `mix`: 0 as it is, -1 off.
- A limb of one bone is for aiming (a gaze, a gun barrel).
- The `rot` of an IK bone is overridden to the degree that IK is on. An IK bone cannot have a volume, and chain bones cannot be used in IK.
- In a game, `skel.MoveTo("footR", x, y)` places the target in canvas coordinates.

### 2.8 skins: changing outfits

```jsonc
"skins": {
  "outfit": {                    // a group. One option of each group is worn at a time
    "default": "school",         // left out: the first. null: nothing
    "options": {
      "school": ["body"],        // these layers show
      "casual": ["body casual", "sleeve casual"]
    }
  },
  "hat": {
    "default": null,
    "options": { "beret": { "show": ["beret"], "hide": ["hair top"] } }   // hide layers are hidden while it is worn
  }
}
```

- The drawing order is set by `layers` alone, so the front and back of one garment can lie on either side of the body.
- A layer listed in the `show` of any option is visible only while that option is worn. A layer listed nowhere is always visible. Several options can use the same layer.
- `hide` wins over `show`.
- `none` cannot be an option name. `check` and `looks` assume that a group with a default other than null and two or more options always has one worn.
- List a layer cut by `clip` in the same option as the layer that cuts it. When the cutting layer is hidden, the cut layer is still drawn inside its shape.
- All bones and physics are computed whatever is worn, so motion and swaying do not break when clothes change.

### 2.9 helpers: joints that move by themselves

Bones that work out their own position and angle from other bones, without being in a clip. They keep a bent elbow from thinning, swell muscles, hold a scarf between head and body, and wobble soft places such as a belly or cheeks. They are computed at runtime, so clips stay small, and they follow correctly when IK, physics or game code moves the bones.

```jsonc
"helpers": {
  "elbow": {
    "parent": "upper", "at": [505, 271], "tip": [505, 241],  // as in bones. depth works too
    "bend": "lower"                      // joins the folded inside with a curve and fills out the outside
  },
  "biceps": { "parent": "upper", "at": [455, 300],
    "react": [{ "from": "lower.rot", "to": "sy", "keys": [[-130, 0.2], [0, 0]] }] },  // swells as the arm folds
  "neck":  { "parent": "body", "at": [320, 258], "place": { "head": 0.5 }, "rotate": { "head": 0.5 } },  // follows the head halfway in both position and angle
  "blade": { "parent": "body", "at": [380, 320], "aim": { "target": "hand", "mix": 0.4, "stretch": 0.5, "bulge": 1 } },
  "belly": { "parent": "body", "at": [320, 415], "spring": { "freq": 2.6, "damping": 0.16, "max": 26, "sag": 8 } }
}
```

| Key | What it does |
|---|---|
| `place` | Adds a share of how far another bone's pivot has moved relative to the parent. The spacing in the picture is kept. The shares add up to at most 1, and the rest follows the parent |
| `rotate` | Adds a share of the angle between another bone and the parent. -2 to 2; negative turns the other way |
| `aim` | Keeps facing that bone's pivot. A name alone is enough. `mix` (default 1) is how far it follows, `stretch` (0 to 1, default 0) how much it lengthens and shortens with the distance, and `bulge` (0 to 1, default 0.5) how much it thickens as it shortens; 1 keeps the area |
| `bend` | Tidies a folding joint such as an elbow or knee. The inner outline becomes a quadratic Bezier curve tangent to both bones, and the outside keeps its thickness. The size of the curve comes from the `fade` in the layer's `limb` (half on each side of the joint). `at` and `parent` must equal those of the bone, and the helper must come right before that bone in the layer's `limb`. Not used with `rotate` or `aim` |
| `react` | Measures `from` and sets `to` (`rot`, `x`, `y`, `sx`, `sy`) by the curve in `keys`. Smooth between keys, and constant beyond both ends. Several are added together |
| `spring` | A soft mass hung from the pivot by a spring. It lags when the speed changes, overshoots and comes back |

- `from` is `"bone.rot"` (degrees), `"bone.x"`, `"bone.y"` (px), `"bone.turn"`, `"bone.nod"` (degrees) or `["bone", "bone"]` (px by which the distance between two pivots has changed). It measures not the channel but **the actual pose after IK and physics**, relative to the parent. In the picture as drawn all of them are 0. Only `turn` and `nod` are channel values.
- `keys` whose value at 0 is not 0 are an error. As long as nothing moves, you always get the original picture.
- `freq` (default 2.5 Hz) and `damping` (default 0.25) of `spring` mean the same as in chains. `swing` (default 1) is how strongly motion is felt, `max` (default 30) the farthest it can stray in px, and `sag` (default 0) how many px it droops under double weight. When the body tilts or the figure is turned, it leans toward the bottom of the screen by `sag`, and it also feels `gravity`. At constant speed it stays in place.
- The channels are `rot`, `x`, `y`, `sx`, `sy`, `mix` (-1 to 0; at -1 it only follows the parent) and `swing` (added scale, only with a spring). The value of its own channel is added to the computed result.
- A helper can follow other helpers and chain links (`lockR_2`), and can be the parent of other bones or an IK target. It can also serve only as a step in a calculation, with no picture bound to it. The order of writing does not matter, but a cycle is an error. It cannot follow its own descendants.
- It cannot have a volume or be a bone of an IK limb.
- Bind soft places with `"zones": { "belly": [x, y, rx, ry] }`. They move less toward the edge of the ellipse, so they deform smoothly without a seam.

## 3. Order of computation

Each step (1/120 s) does the following.

1. Evaluates the clip to get the values of controls and channels. While one clip gives way to another, the two are blended.
2. Computes bone matrices, parents first. If the parent has a volume, the child's pivot is pushed along with it.
   A helper is computed after every bone it follows. The order is: position and scale of `react` → `bend` → `place` → `spring` → `rotate` → `aim` → angle of `react` and its own `rot`.
3. For an IK limb, computes the target first, then both bone angles together when the first bone's turn comes.
4. Integrates the angle and length of every chain bone. The target angle is `(1 − hang) × parent angle − hang × figure angle + rot`, and the pivot's velocity and acceleration, wind and gravity come in as forces. Length is the same spring under the force along the link. Wind and gravity are relative to the screen. Forces are divided by the **length of the whole chain**, not of the link; divided by the link, they would be amplified like a whip toward the tip. Anything too stiff or too strong to follow in one step is weakened while keeping its resting place, so no allowed value diverges.

When drawing, the position of each vertex is found in the order **warp → volume push → weighted sum of bones**.

## 4. Runtime API (C#)

```csharp
var rig  = Rig.Load(jsonText, imageAlphaLoader);  // on failure rig.Issues holds every problem
var skel = new Skel(rig);
skel.Play("idle", fade: 0.3f);
skel.Set("blink", 1f);                            // added on top of the clip
skel.Update(deltaTime);
skel.Moved(dx, dy)                                // pixels the figure itself moved along its own axes. Hair lags. More than 500 px in one Update counts as a teleport
skel.Turned(degrees, x, y)                        // degrees the figure itself turned clockwise about (x, y) on the canvas. Bone angles stay;
                                                  // hair lags, then hangs toward the bottom of the screen. More than 90 degrees in one Update counts as a teleport
skel.Settle(time)                                 // places it at that time with physics at rest. The angle of the figure is kept
skel.ResetPhysics()                               // keeps the time and puts physics at rest in the current pose. For after a teleport or reappearing
skel.Physics = SkelPhysics.Hold                   // Run is the default, Hold freezes the current shape and follows the parent, Off is stiff like mix -1. No jump when going back to Run
skel.MoveTo("footR", x, y)                        // moves a bone's pivot to canvas coordinates
                                                  // to pin a bone that the clip moves too, every frame: Update(dt), MoveTo, Update(0)
skel.OutOfReach(ik)                               // pixels by which the target is out of reach
skel.Wear("outfit", "casual")                     // null or "none" takes it off
skel.Worn("outfit"); skel.Visible(layer)
skel.Vertices(layer)                              // array of xy in canvas pixels
```

### Unity

The `unity/` folder is the package as it is. The core source is inside it, and the command line builds the same files.

1. Put `"com.woora.runtime": "file:<path to the unity folder>"` in the project's `Packages/manifest.json`.
2. Copy `rig.json` and the layer folder under `Assets`. The files made by `woora atlas` can go in instead of the layers.
3. Select `rig.json` and choose **Assets > Woora > Make Prefab**. If the layers are there, the atlas is packed anew. Running it again keeps the values set on the prefab. Without a window, use `-executeMethod Woora.EditorTools.SkelImport.FromCommandLine -wooraRig Assets/Name/rig.json`.

On the prefab's `SkelPlayer`, call `Play("idle")`, `Set("blink", 1)`, `Wear("outfit", "navy")` and `MoveTo("footR", world position)`. The origin is the bottom centre of the canvas. Set what is worn at first in `outfits` in the inspector.

When the object is moved or turned, hair lags, then hangs toward the bottom of the screen.

- `inertia` is how strongly movement is felt. It does not affect turning. To not feel turning, switch off `feelTurning`.
- Angles are measured in the world XY plane, assuming the camera looks along +z. Mirroring an upright figure (negative scale, 180 degrees about y) is not a turn. Mirroring it while tilted counts as a teleport.
- After a teleport, call `ResetPhysics()`; that move and turn are not felt. Choose `Run`, `Hold` or `Off` with `Physics`.

### Atlas

`woora atlas rig.json` gathers all layer pictures on one `atlas_0.png` (then `atlas_1.png` and so on) and writes `atlas.json`. It does not change the rig. Width and height are powers of two; otherwise Unity does not compress a texture with mipmaps. `--pot 0` packs tighter.

```jsonc
{ "wooraAtlas": 1, "pages": [{ "image": "atlas_0.png", "size": [2048, 1536] }],
  "images": { "face.png": { "page": 0, "at": [4, 4], "size": [401, 429], "grid": [17, 18], "cells": "ff3c…" } } }
```

- `pad` pixels around each picture are left free, and transparent areas take the colour of the nearest opaque one, so no dark fringe appears at the edges.
- `cells` are the cells of the mesh grid that contain picture (one bit each, in hexadecimal). The first cell is the highest bit of the first digit. This lets Unity build the same mesh without reading the texture. When layers with different grids share a picture, it is packed once and the other grids go in `"layers": { "name": { "grid", "cells" } }`.
- Visible layers are gathered in order into one mesh. With a one-page atlas, one figure is one draw call.
- For `clip`, the mesh of the cutting layer carries the coordinates of the cut layer, and the shader multiplies the alpha. If the cut layer is fixed to a single bone without a volume, it is cut as smoothly as in the command-line renderer. Otherwise it is cut with a stencil: the edge is hard and there are about four more draw calls. Give each iris its own bone.

## 5. Commands

| Command | What it does |
|---|---|
| `woora import picture.psd -o folder` | writes the layers as PNG and a starter rig |
| `woora review rig.json` | `check`, `range`, `sheet`, `trace` and `shake` in one go: one report and one picture |
| `woora diff before.json after.json` | tells what looks or moves differently after an edit, and what does not |
| `woora check rig.json` | reports format errors and rigging problems as JSON |
| `woora info rig.json` | summarises names, channels and ranges |
| `woora view rig.json --set head.turn=12 --show bones,grid` | draws one pose |
| `woora range rig.json` | draws each control at minimum, middle and maximum in one picture |
| `woora sheet rig.json --clip idle --frames 12` | lays a clip out in one picture |
| `woora trace rig.json --clip idle` | gives the range, speed and loop seam of bone tips as numbers and a picture of their paths |
| `woora shake rig.json` | moves the whole figure and gives the response of the hair as numbers and a picture |
| `woora video rig.json --clip idle -o idle.mp4` | makes a video or a set of transparent PNGs |
| `woora looks rig.json` | draws every outfit of each group in one picture |
| `woora atlas rig.json` | packs the layers into an atlas |

Every command that draws accepts `--wear outfit=casual,hat=none`. `--show ik` marks limbs and targets, `--show helpers` the helper joints and the bones they follow.

`review` is the quickest way to look at a whole rig. Its picture shows the rest pose, every control at both ends, the peak of each shake and eight moments of every clip. The report has the issues of `check`, the points that move most in each clip, and for each chain the shake that moves it most. Narrow it with `--clip idle,wave`. Use the single commands to look closer.

`diff` compares two rigs with the same canvas at rest, with every control at both ends, in every outfit, and at 24 moments of every clip. The same rig always moves the same way, so every difference comes from the edit.

- `changed`: poses and clips that differ, with the worst moment, the share of pixels, the box around them, and the layers that moved and how far (px). `unchanged` lists the rest
- `swings`: chains that answer a shake differently, as [before, after]
- `added`, `removed`, `newPictures`, `clipLengths`: what is in only one of the rigs, layers with another picture, and clips of another length
- `notComparable`: layers whose mesh changed, so only their pixels are compared
- A layer counts as moved from 0.05 px, and a pixel as different from 3 steps of 255. Things that happen only between the 24 moments can be missed

Pictures missing next to one rig are taken from the other, so the version before an edit can be a lone file: `git show HEAD:hero/rig.json > before.json`, then `woora diff before.json hero/rig.json`.

`shake` tries three things from a resting pose. `step` is a quick step sideways, `hop` a jump and landing, and `tilt` a lean of 15 degrees about the feet and back. With `--clip` it does them during the clip. In the picture the camera follows the figure but does not tilt. For each chain and each helper with a `spring` it gives:

- `lag`, `peakAt`: the farthest the tip gets (px) from where it would be without physics, and when. With a clip or wind, the distance they cause is included
- `stretch`: the most any link shortened and lengthened (%)
- `swings`: how many times it passed its place after the movement ended
- `settle`: seconds from the end of the movement until it rests. null if it does not rest within 10 seconds
- `folds`: layers that folded or tore during the movement, and the worst moment

Try a different gravity with `view --set gravity=-1`. `range --only gravity,lockR.wind` draws global and chain channels too.

Rigging problems that `check` finds: loops that do not close, layers that fold or tear at either end of a control or during a clip (layers with a warp are left out, since they fold on purpose), chains with no layer bound to them, helpers that nothing uses, layer pictures cut off at an edge, limbs that cannot reach their target during a clip, layers that can never be seen, and layers shown without the layer that cuts them.

The examples are `danmu` (physics, outfits, and helpers for brows, shoulders, collar and sleeves), `examples/walker` (walking with IK) and `examples/bear` (helpers).

All results are JSON. On failure the exit code is not 0. `woora test` verifies the core with small rigs whose answers are known. Building needs the .NET SDK, 8 or newer, on Linux, macOS or Windows (`woora.cmd` in cmd and PowerShell). On a Mac without the SDK, the compiler that comes with Unity is used; setting `WOORA_UNITY` picks it even when there is an SDK.

## 6. Not in v1

An editor for people, Spine and Live2D file compatibility, event tracks, IK with three or more bones, hair collision, and loading outfits from another file at runtime. When they are needed, the format version goes up.
