# woora specification v1

English | [한국어](SPEC.ko.md) | [日本語](SPEC.ja.md)

A runtime that moves a layered 2D picture with bones. Its purpose is to let **an agent rig with nothing but a text file and commands, and check the result in images and numbers**. There is no visual editor.

## 1. Principles

1. **A rig is one text file.** `rig.json` holds the bones, how layers are bound, the physics and the clips.
2. **Coordinates are pixels of the original picture.** The top left is (0,0) and y grows downward. Use coordinates as you read them off the picture.
3. **You need not write vertices or weights.** The mesh comes from the alpha, the weights from where the bones are. Only when you really need it, shapes (2.11) move single vertices.
4. **Every channel is the original picture at 0.** Scale 0.01 is 1% larger; alpha -1 is hidden.
5. **Loops close by construction.** Waves only take whole cycles, keys are interpolated periodically, and physics runs ahead until it has settled.
6. **There is one core.** The headless renderer, Unity and Godot use the same C# source. The core does not depend on `UnityEngine`.
7. **Results are deterministic.** Physics runs at a fixed 120 Hz, and the same input gives the same output. Between operating systems, the last digits of sines and cosines can differ, which shifts a few pixels by an invisible amount.
8. **Errors say how to fix them.** They give the place (a JSON path), the reason and similar names. An unknown key is an error, not ignored.

## 2. File format

```jsonc
{
  "woora": 1,
  "canvas": [1280, 1280],
  "images": "layers",            // folder, relative to this file
  "bones": {...}, "helpers": {...}, "chains": {...}, "layers": [...],
  "ik": {...}, "skins": {...}, "faces": {...}, "areas": {...}, "points": {...},
  "warps": {...}, "shapes": {...}, "controls": {...}, "forms": {...}, "openings": {...}, "lattices": {...}, "hair": {...}, "paths": {...}, "clips": {...}
}
```

Bones, helpers, chains, warps, shapes, forms, controls, IK and paths share one set of names, so no two may be the same. Layers have their own, so a `neck` bone and a `neck` layer can exist together. Areas and points have a set of their own too, shared between the two. Names cannot contain a dot (`.`).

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

**volume** treats a head or torso as a rounded solid. With `turn` (left and right) and `nod` (up and down), each vertex is pushed by a different amount depending on its depth, so the head seems to turn. No drawings per angle and no key forms are needed. It only pushes by depth: to draw the outline of a face for each angle, use forms (2.12). `center` is the middle of the head, not of the skin that shows: for a head drawn from the side it lies near the ear.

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
    "limit": 0,                  // motion faster than this (px/s) is felt as this fast. Default 0: no limit
    "root": 0                    // 1 keeps the first links with the parent and lets only the lower ones hang. 0 to 1, default 0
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
  "clip": "eyewhite R",          // shown only inside this layer's alpha. { "outside": "hat" }: only where that layer is not
  "blend": "multiply",           // how it mixes with what is below: normal (default), multiply, add or screen
  "hidden": false,               // true: another drawing of a part, not seen until its .alpha is 1. Default false
  "cut": { "ink": [840, 432] } }  // for a game that cuts it (2.20)
```

- **bind** has four forms.
  - `"head"`: fixed to one bone.
  - `base` + `chains`: follows base up to the root of the chain, then passes over to the chain across `fade` pixels. With several chains, the nearer one counts for more.
  - `base` + `limb`: divides an arm or leg drawn as one picture at its joints. `{"base": "upper", "limb": ["elbow", "lower"], "fade": 50}`. At each joint it passes to the next bone across `fade` pixels. About 0.8 times the thickness of the arm works well; wider than the arm, it bends like a rubber hose instead of a joint. The dividing line goes through the `tip` of the bone before, or through the `at` of the next bone if there is no `tip`. **For a joint that bends only one way, put `tip` in the middle of the arm, and the `at` of the next bone and of the helper on the inner edge of the fold.** With `at` in the middle, the inside passes through itself in a deep fold and a gap opens. A helper with `bend` (2.9) joins the folded inside with a curve. Write the helper right before the bone it passes to; it takes the middle of that joint. The last bone needs a `tip`. Cannot be used with `chains`.
  - `base` + `zones`: `{"shoulderR": [x, y, rx, ry]}`. The centre of the ellipse follows that bone, the outside follows base. With `limb`, it is laid on top.
- **depth**: a single number is the distance in front (+) of or behind (-) the surface of the face. `dome` is how much it follows the curve of the surface: 1 is the front, 0 flat, -1 the back.

- **clip** cuts a layer with the alpha of another one, wherever that one moves.
  - `"eyewhite R"`: shown only inside it. The alpha is multiplied by that of the other layer.
  - `{ "outside": "hat" }`: shown only outside it, such as hair that must not come through a hat, or a sleeve behind a half transparent glass. The alpha is multiplied by 1 - that of the other layer, so all of the layer is there where the other one does not reach or is empty.
  - Only the shape of the other layer counts, not whether it is seen: it cuts in the same way when it is hidden, not worn or faded by `.alpha`. So hair cut by a hat keeps the hole when the hat comes off. For that outfit, show a copy of the hair without the clip.
- **cell**: shows one part of a sheet instead of the whole picture: `"grid": [4, 2], "cell": 5` or `"cell": [x, y, width, height]` (2.14).
- **mesh** can also be written vertex by vertex, as a converter does with a mesh made in another program (`woora convert`). By hand it is hardly ever worth it.

```jsonc
{ "name": "leg", "image": "leg.png",
  "mesh": {
    "points": [100, 100, 200, 100, 200, 200],     // x, y of each vertex on the canvas, in the rest pose
    "uv": [0, 0, 40, 0, 40, 20],                  // the place of each in the picture, in px of the picture. Left out: its place less "at"
    "triangles": [0, 1, 2],                       // three vertices each, counted from 0
    "bones": ["hip", "shin"],                     // these two in place of "bind"
    "weights": [[0, 1], [0, 1], [0, 0.3, 1, 0.7]] // for each vertex [number in bones, share, ...], up to four bones
  } }
```

  The picture may lie turned, stretched or mirrored in such a mesh, and `at` is needed only without `uv`. `check` does not look for folds in it. In Unity it is always clipped with the stencil (section 4).
- **hidden**: for a second drawing of the same part. One drawing of an arm turns well by some 30 degrees. Folded much further it looks like a hose, and it can never point at the viewer. So draw the raised arm too, give it its own bones, mark it `hidden`, and change over with a control while the arm moves fast:

```jsonc
"armUp": { "range": [0, 1], "drive": { "arm up.alpha": 1, "arm.alpha": -1 } }       // controls
"armUp": { "keys": [[0, 0, "step"], [0.3, 1, "step"], [2.2, 0, "step"]] }           // in the clip
```

  Turn both drawings towards each other at the change, so that the hand goes on along one path. A third drawing in between, with the forearm towards the viewer, makes it smoother. `examples/claude` does this in `wave` and `shy`.

- **blend**: how the colours of the layer mix with everything drawn before it, the background too. With the colour below `D`, the layer's colour `C` (both 0 to 1) and its alpha `a`, which is that of the pixel times the clip and `.alpha`:

| `blend` | Result | For |
|---|---|---|
| `normal` | `D(1-a) + Ca` | |
| `multiply` | `D(1-a) + DCa` | shadows, blush. White changes nothing |
| `add` | `D + Ca`, at most 1 | glow, sparks. Black changes nothing |
| `screen` | `D + Ca - DCa` | soft light, haze. Black changes nothing |

  Where nothing is below (`--bg none`, transparent `.webm` and PNG), there is nothing to mix with, so the layer is shown as in `normal`; over a half transparent place, in proportion (the W3C compositing formulas). To keep a shadow from reaching past the body, `clip` it to the body. `import` takes multiply, linear dodge (add) and screen over from a PSD. It draws other modes, and modes set on a folder, as normal and lists them under `blendModesLost`.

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

A warp moves things only up and down. That is enough for a face seen from the front. For an eye drawn from the side or at three-quarters, use an opening (2.13).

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

`base`, `wave`, `noise`, `keys` and `pulse` in one track are added together. `delay` (seconds) shifts the whole track later. A track targets a control, a channel (`head.rot`), a warp (`lidR`), a shape (`puff`), a layer's alpha (`mouth.alpha`), a chain channel (`lockR.mix`), `wind` or `gravity`.

**Easing.** The third value of a key says how the value goes **from this key to the next**. On the last key it is the way back to the first in a loop, and is not used otherwise.

```jsonc
"arm.rot": {
  "keys": [[0, 0], [0.4, 30, "outBack"], [1, 10, { "bezier": [0.2, 0, 0, 1] }], [1.5, 0]],
  "ease": "inOutSine",                         // for keys that name none
  "repeat": 2, "yoyo": true, "pause": 0.2      // there, pause, and back
},
"earL.rot, earR.rot, tail.rot": {              // several targets, each 0.1 s after the one before
  "stagger": 0.1,
  "keys": [[0, 0], [0.3, 12, { "outElastic": { "amplitude": 1.2, "period": 0.4 } }], [1.1, 0]]
}
```

- `smooth` (default, runs through the keys without a stop or overshoot), `linear`, `step` (holds the value until the next key), or `in`, `out`, `inOut` followed by `Sine`, `Quad`, `Cubic`, `Quart`, `Quint`, `Expo`, `Circ`, `Back`, `Elastic`, `Bounce`. These are the curves known from tween libraries.
- With parameters, write `{ name: parameters }`. `Back` takes `overshoot` (1.70158, which goes 10% past). `Elastic` takes `amplitude` (1, at least 1) and `period` (0.3, the share of the way that one swing takes; `inOut` has 0.45 of each half). `bezier` takes `[x1, y1, x2, y2]` as in CSS. All of them start and end exactly on the keys.
- `ease` of a track is for the keys that name none.
- `repeat` is how many times the keys are played, 1 to 1000. A play goes from the first key to the last. All plays must fit into `length`. With `yoyo` every second play runs backwards, easings too, except that `step` still holds the value it has reached. The return counts as a play; `yoyo` alone means 2. `pause` is the time (s) between two plays, in which the value holds.
- Without `yoyo` the last key must have the value of the first, or the value would jump. To jump on purpose, end with a `step` key and then the first value. A loop goes from the end of the last play to the first key by itself, as with single keys.
- A track may name **several targets**, separated by commas. They all get the same motion. With `stagger` (seconds) each starts that much after the one before; a negative one starts with the last target. It adds to `delay`. In a loop the late ones wrap around; in a clip that does not loop they finish after its end, so leave time. A target can have only one track in a clip.

#### 2.6.1 events: moments the game is told about

```jsonc
"walk": {
  "length": 1,
  "tracks": {...},
  "events": {
    "step": [0.35, 0.85],                  // name: list of times (s)
    "hit": [[0.4, 12], [0.9, "heavy"]]     // one number or text can go with each
  }
}
```

When `Update` passes that time, `skel.Event` tells it once. The pose is not affected.

```csharp
skel.Event += e => { if (e.Name == "hit") Damage(e.Number); };   // e.Name, e.Clip, e.Lane, e.Time, e.Number, e.Text
skel.Ended += (clip, lane) => skel.Play("idle", 0.2f, lane);     // once, when a clip that does not loop has ended
```

- Times run from 0 to `length`, in increasing order within one name. Names cannot contain a dot.
- A loop tells them on every pass. Its end is the same moment as its start, so a time equal to `length` is an error; write 0. A loop with events cannot be shorter than 1/120 s.
- An event at time 0 comes with the first `Update` after `Play`.
- Events, `order` keys and `step` keys written at the same time happen in the same frame. The listener already sees the changed order and pose.
- Whatever the frame rate, the same events come in order of time. At the same moment, the lower lane comes first. None is missed or repeated, even if a frame is long or the clip is shorter than a frame. One `Update` moves on by 0.25 s at most.
- They are told at the very end of `Update`, after the pose has been computed. The listener may call `Play`, `Stop`, `Set`, `Wear` and `Settle`. The remaining events of a clip that this replaces or stops are not told.
- A clip that is fading out and a lane at strength 0 tell neither events nor `Ended`, and do not catch up later.
- `Settle` tells nothing. An event at exactly the time it moves to comes with the next `Update`.

`info` shows the events of each clip, and `trace` lists those of one pass in order.

#### 2.6.2 Lanes: clips on top of each other

Plays several clips together, such as waving while walking. Lanes run from 0 to 15, and a higher number lies on top. Nothing has to be written in the rig.

```csharp
skel.Play("walk", 0.2f);                         // lane 0
skel.Play("wave", 0.2f, lane: 1);                // covers only what wave has tracks for. The rest goes on as in walk
skel.Play("breathe", 0.2f, lane: 2, add: true);  // adds to the values below instead of covering them
skel.Strength(1, 0.5f);                          // strength of the lane, 0 to 1. Stays until changed
skel.Stop(1, 0.3f);                              // fades out. At once when no time is given
skel.PlayingOn(1);                               // name of the clip on that lane. null if there is none or it is fading out
skel.Play("jump", 0.2f, ease: "outCubic");       // how the fade runs, by the names of 2.6. Stop takes it too
```

- From the lowest lane up, each target becomes `value below × (1 − covering share) + Σ share × value`. A share is the strength of the lane × how far that clip is blended in. A clip played with `add` covers nothing. Controls and wind follow the same rule; wind is blended by its value when it reaches each place. `Set()` is added on top of all lanes.
- Only targets with the same name cover each other. If the lower clip moves an eyelid with the control `blink` and the upper one moves the same eyelid with the warp `lidR`, they add up.
- A clip starting on an empty lane fades in from nothing. Only on lane 0 does it appear at once. Calling `Play` or `Stop` again during a change causes no jump. A share stays within 0 to 1, so an `ease` that overshoots is cut off there.
- `Stop` with a shorter time on a lane that is already fading out speeds it up. A longer time is ignored.
- Every lane has its own clock. A clip that does not loop stays in its last pose until it is stopped or replaced. `Playing` and `Time` are those of lane 0.
- `Settle(at)` finishes every blend and moves only lane 0 to `at`. The other lanes stay at their own times, and physics is settled with all lanes together.

On the command line, `--over wave,nod:add` puts clips on lanes 1, 2 and so on. For commands that draw one pose, `--t` applies to all lanes. `seam` in `trace` compares the start and end of one pass of the `--clip` clip, so with a clip of another length on top it may well not be 0.

#### 2.6.3 order: changing the drawing order

Moves layers in front of or behind others during a clip, as when an arm goes behind the body and comes out again.

```jsonc
"turn": {
  "length": 2,
  "order": [
    [0.4, { "arm R": { "behind": "body" } }],   // from 0.4 s the right arm is right behind the body
    [1.2, {}]                                   // from 1.2 s the original order
  ],
  "tracks": {...}
}
```

- A key is `[time, layers to move]` and sets the whole order until the next key. It does not continue from the key before, but always starts from the rig's `layers`. `{}` is the original order.
- `behind` is right behind that layer, `front` right in front of it. Use one of the two. Several are moved in the order written. Layers that belong together, such as a sleeve, are written separately: `{ "arm R": { "behind": "body" }, "sleeve R": { "front": "arm R" } }`.
- Before the first key, a loop uses the order of its last key. A clip that does not loop uses the original order.
- Orders are not blended; they change at that moment. Choose a time when the two layers do not overlap and nothing seems to pop.
- While clips change, the clip with the largest share decides. With several lanes, the highest lane with an `order` decides. A lane below half strength, or more than half faded out, does not. If no clip decides, it is the original order.
- A layer cut by `clip` keeps the shape of the layer that cuts it even when the two are apart in the order. Behind it, it would be covered, so `check` warns, but not for a layer shown outside of it. It also warns about a key with the same order as the key before.
- In code, `skel.DrawOrder` is the current order (layer numbers, back to front), and `skel.OrderVersion` grows each time it changes.

### 2.7 ik: limbs that reach for a target

```jsonc
"legR": {
  "bones": ["thighR", "shinR"],  // one or two. The second is a child of the first
  "target": "footR",             // the end reaches this bone's pivot
  "bend": 1,                     // optional. 1: the second bone folds clockwise (for a hanging leg, the knee goes right on the screen). Left out: the way it is bent in the picture
  "soft": 12,                    // optional. Straightens slowly over the last pixels so the knee does not snap
  "stretch": 0.3,                // optional. Lengthens by up to this share when the target is far. 0.3 is 30%. 0 to 2, default 0: does not lengthen
  "mix": 1                       // optional. 0 off, 1 follows fully
}
```

- The end point is **where the target was in the original picture**. That place is taken as attached to the last bone, so as long as the target does not move, you always get the original picture.
- If the limb is almost straight in the picture, `check` warns. Move the joint a little toward the side it should bend. A `bend` against the picture is an error.
- `soft` cannot exceed the length left until the limb is straight in the picture. Just before it is straight, the end lags slightly behind the target.
- With `stretch`, when the target is farther than the straight limb, both bones lengthen by the same ratio so that the end reaches it. They grow only along the bone; the thickness stays. Within reach it is exactly as without `stretch`.
- Only pictures bound to those bones lengthen. Bones hanging from them, such as a hand, and chains and helpers keep their size and shape and only move along. A helper with `bend` is part of the limb's picture, so it lengthens with it and the seam fits.
- With both `soft` and `stretch`, the lag from `soft` is made up by length too, so the end stays on the target. Just before `stretch` is used up, the end slows to a stop.
- The target must not be a descendant of the limb. To keep a foot on the ground, put the target under `root` and the body elsewhere: the body moves, the foot stays.
- Move the target bone with `x` and `y`. The channel `legR.mix` is added to the rig's `mix`: 0 as it is, -1 off. It scales the lengthening too.
- A limb of one bone is for aiming (a gaze, a gun barrel). With `stretch` it lengthens up to the target when that is farther than in the picture, and does not shorten when it is nearer.
- The `rot` of an IK bone is overridden to the degree that IK is on. An IK bone cannot have a volume, and chain bones cannot be used in IK.
- In a game, `skel.MoveTo("footR", x, y)` places the target in canvas coordinates. `skel.OutOfReach(ik)` is how many px are still missing at full length, `skel.Lengthened(ik)` the share by which it is longer now.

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
  },
  "cloak": {
    "default": null,
    "options": { "long": { "show": ["cape"], "with": ["cape", "collar"] } }   // bones, helpers, chains, IK and paths that move only while it is worn
  }
}
```

- The drawing order is set by `layers` alone, so the front and back of one garment can lie on either side of the body. To change it during a clip, use `order` (2.6.3).
- A layer listed in the `show` of any option is visible only while that option is worn. A layer listed nowhere is always visible. Several options can use the same layer.
- `hide` wins over `show`.
- `none` cannot be an option name. `check` and `looks` assume that a group with a default other than null and two or more options always has one worn.
- List a layer cut by `clip` in the same option as the layer that cuts it. When the cutting layer is hidden, the cut layer is still drawn inside its shape, or with `outside` still has the hole. `check` warns about both.
- `with` takes names of bones, helpers, chains, IK and paths. Name a whole chain, not a link (`cape_2`). What is listed in the `with` of any option moves only while that option is worn. Several options can use the same name; wearing any one of them is enough.
- What is in no `with` is always computed, whatever is worn, so motion and swaying do not break when clothes change.
- While something is off:
  - A bone or helper stays attached to its parent as drawn and ignores its own channels. Bones and chains hanging from it are off too.
  - A chain is stiff, as with `mix` -1 and `rot` 0, and its physics is not computed.
  - IK turns nothing. The bones of the limb still move by their own channels. If a bone of the limb is off, the IK is off too. A path that is off leaves its bones to their own channels in the same way.
  - A helper that follows a bone that is off, or an IK whose target is off, sees a bone that rests on its parent.
- When switched on, chains and soft masses start at rest in the pose, wind and gravity of that moment. They begin to feel the parent's motion over 0.1 s, so they do not jump even during a fast move. If switching on or off moves other bones, the chains hanging from them are carried along without feeling it.
- What `Wear` changes shows in the pose from the next `Update`. `Update(0)` changes the pose without moving time.

#### 2.8.1 tuck, waist: a top inside the trousers or over them

```jsonc
"skins": {
  "bottom": { "default": null, "options": {
    "jeans": { "show": ["jeans", "belt"], "waist": [[178, 394], [240, 397], [302, 394]] }        // the upper edge of the waistband
  } },
  "top": { "default": null, "options": {
    "shirt": { "show": ["shirt", "print", "sleeves"], "tuck": ["shirt", "print"] }               // these layers go into it
  } }
}
```

Whatever is put on later goes on top. Put on the jeans and then the shirt, and the shirt hangs over them. Put on the shirt and then the jeans, and the shirt is tucked in. Nothing has to be drawn or written for each pair: every `tuck` fits every `waist` of another group.

- **waist** is a line of two or more places from the left end of the waistband to the right end, or `{ "line": [...], "layers": ["jeans"] }`. `layers` are those that cover what goes in; left out, all that the option shows. Name them if the option also shows something behind the body.
- **tuck** is a list of layers that the option shows, or `{ "layers": [...], "puff": 6, "rise": 70 }`. List everything that is on the cloth, such as a print. Leave out sleeves, which must be layers of their own.
- Tucked in, those layers are drawn right behind the waist, and right in front of it when they hang over. Nothing else changes places, so put the layers of tops and bottoms next to each other in `layers`. An `order` key of a clip (2.6.3) is applied first.
- The picture is gathered at the waist. What is below the line is pressed into a short strip behind the waistband. What is wider than the line is brought in over `rise` px above it (default 0.6 times the width of the waist), where the cloth bulges by `puff` px (default 0.05 times). The border of the picture moves as a whole, so an outline keeps its width. Over the waist the picture is as drawn.
- Draw the trousers up to the waistband and the top down to its hem, also where they cover each other.
- The chains that `tuck` layers are bound to are off while these are inside, as with `with`. Another layer bound to the same chain stands still too.
- Layers in `tuck` get a mesh of at most 8 px, unless `mesh` says otherwise.
- With several waists at once the top goes behind all that were put on after it, and the last of them shapes it.
- At the start nothing has been put on later, so it is as the layers lie: behind the waist is in. Wearing what is worn already changes nothing; take it off first.
- `Tuck("top", true)` puts the top in, and `false` takes it out, whatever was put on first. This holds also for other clothes of that group until `Tuck("top", null)`. `Tucked("top")` says whether it is in. Both show at once, like `Wear`.
- `check` warns about a top that still shows below the line, about layers that lie between the two in the drawing order, and about a `tuck` or a `waist` that has no counterpart.

[examples/closet](examples/closet/rig.json) has two tops and two bottoms: `woora looks examples/closet/rig.json`.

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

### 2.10 areas, points: where things hit and where things attach

**areas** are closed outlines for a game to ask "was it touched or hit here?". **points** are places and directions to attach a sword or an effect. Neither shows in the picture.

```jsonc
"areas": {
  "head":  { "bind": "head", "ellipse": [320, 160, 108, 96] },        // [x, y, rx, ry]
  "belly": { "bind": { "base": "body", "zones": { "belly": [320, 420, 130, 125] } }, "ellipse": [320, 415, 85, 80] },
  "arm":   { "bind": { "base": "upper", "limb": ["elbow", "lower"], "fade": 50 },
             "polygon": [[470, 265], [620, 262], [626, 335], [470, 335]], "depth": 0 }   // depth is optional
},
"points": {
  "hand": { "bone": "lower", "at": [600, 300], "angle": 0, "depth": 0 }   // angle (degrees, clockwise) and depth are optional
}
```

- Use either `ellipse` or `polygon`. A `polygon` has 3 or more corners, may be concave, and can go around either way.
- `bind` and `depth` mean the same as in a layer (2.3). Written exactly as in a layer, the area bends, sways and turns exactly like that picture. Long sides of an area that bends are divided automatically. Areas do not follow warps, shapes and forms, except for the bones that a form lists.
- Where areas overlap, **the one written later is on top**. They are always there, whatever the order of layers, the outfit or the alpha.
- The `bone` of a point can be any bone, including helpers and chain links (`lockR_2`).
- The angle of a point is where its right-hand axis points on the screen (-180 to 180 degrees). In the picture as drawn it is `angle`. If the bone is mirrored left to right, 0 becomes 180 degrees; mirrored only top to bottom, 0 stays 0.
- An area or point may have the name of a bone or layer, but no area and point may share one.
- `view --show areas` draws outlines and points. `check` reports areas off the canvas, and outlines that cross themselves as drawn, at either end of a control or during a clip. For a limb that folds deeply, give each bone its own area.

### 2.11 shapes: deforming by points and vertices

Changes a shape by pushing a few points or a single mesh vertex. For deformations that are awkward with bones or warps: puffed cheeks, the corner of a mouth, a pressed cushion.

```jsonc
"shapes": {
  "puff": {
    "layers": ["face", "blush R"],     // layers that move together
    "points": [                        // [x, y, dx, dy]: moves (x, y) of the picture by (dx, dy)
      [400, 205, 16, 2],
      [350, 205, 0, 0]                 // 0, 0 holds that place still
    ],
    "radius": 80                       // optional. This far from the points nothing moves (px)
  },
  "dent": {
    "vertices": { "face": [[314, 90, 0, 9]] }   // moves only the one mesh vertex nearest to this place
  }
}
```

The name is the channel. 0 is the original picture and 1 the shape as written; between and beyond (-0.5, 1.5) it is proportional. To move it over time, write a track in a clip: `"puff": { "keys": [[0, 0], [0.3, 1], [1, 0]] }`. It also works in the `drive` of a control and with `Set()`. Several shapes and warps that move the same place add up.

**points**
- A point moves exactly as far as written, and its surroundings follow smoothly. `radius` is 1 to 4000.
- Left out, `radius` is the largest of 2 times the (median) distance between neighbouring points, 4 times the longest move, and 5 times the mesh spacing.
- The movement depends only on the position in the picture. List touching layers together in `layers` and the seam does not open.
- Between mesh vertices the picture is straight, so a point in the middle of a cell moves a little less. If the difference is large, there is a warning: make the layer's `mesh` smaller or put the point on a vertex.
- If two points close together move differently and `radius` is large, the surroundings are pushed farther than the points. If it is severe, there is a warning. 2 to 4 times the distance between points works well.
- The same place twice is an error. One shape takes up to 256 points.

**vertices**
- Find vertices with `woora view rig.json --show vertices --layers face`. It marks every vertex with a dot and, where there is room, writes its picture coordinates. Enlarge with `--crop` and `--size` to see them all.
- It is an error if the vertex is farther away than one mesh cell, or if two entries mean the same vertex.
- Changing `mesh` changes where the vertices are. Only single cells bend, so use `points` for smooth deformations.

- For a layer with a written mesh (2.3) it can also be a plain list for all its vertices, in their order: `"vertices": { "leg": [0, 0, 4, -6, 0, 0] }`.

`points` and `vertices` in one shape add up. Inside a volume, the depth of the original place is kept. `check` reports layers that fold or tear at 1.

### 2.12 forms: a look for each value of one to three controls

Writes how the picture looks at chosen values of a control, as with the key forms of Live2D. Between those values one look goes over into the next. Use it when every angle of a face should have its own outline, which the push by depth of `volume` cannot give.

```jsonc
"forms": {
  "face look": {
    "by": ["turn", "nod"],             // one to three controls or channels
    "layers": ["face", "nose", "mouth", "eyewhite L", "iris L"],   // layers that change together
    "bones": ["earring"],              // optional: bones and chains carried along by their pivot
    "points": { "chin": [841, 588], "cheekR": [781, 540], "cheekL": [901, 540], "nose": [841, 536] },
    "radius": 130,                     // optional, as in shapes
    "mirror": 841,                     // optional: keys for one side of the first control also give the other, mirrored at this x
    "keys": [
      { "at": [14, 0],  "move": { "chin": [12, 0], "cheekR": [2, 0], "cheekL": [8, 0], "nose": [17, 0] } },
      { "at": [0, 10],  "move": { "chin": [0, 7], "cheekR": [0, 2], "cheekL": [0, 2], "nose": [0, 13] } },
      { "at": [14, 10], "move": { "chin": [10, 6], "cheekR": [2, 2], "cheekL": [7, 1], "nose": [16, 12] } }   // optional: a corner of its own
    ]
  }
}
```

- **points** name places of the picture. A key says how far each goes, in px from the picture as drawn. **A point that a key leaves out is held still.** Around the points the picture follows smoothly, as with the `points` of a shape (2.11).
- 0 (or `[0, 0]`) is the picture as drawn and needs no key. With one control `at` may be a plain number.
- The values in `at` make a grid. Inside a cell the four corners are mixed in proportion; past the last key the look stays. **A combination without a key is the sum of its row and its column**, so start with the keys on the two axes and add a corner only where the sum looks wrong.
- With three controls `at` has three numbers, and the looks fill a block instead of a sheet. A combination of two that has no key is the sum of the two. Where all three act without a key, what each two of them do together counts, also as it was written: `turn` + `nod`, plus `turn` + `tilt`, plus `nod` + `tilt`, less what each does alone. So write the keys of one, then of two, and those of all three only where that still looks wrong.
- A mirrored look gives way to a key written for the same values. Only the first control is mirrored.
- A control may have no channel of its own: `"turn": { "range": [-14, 14], "drive": {} }`. `by` also takes a channel such as `head.turn`, with its value after clips, controls and outfits.
- `bones` moves a pivot by as much as the picture moves there, and all that hangs from it goes along, chains with their springs. A layer that hangs from a listed bone must not be in `layers` too, or it would move twice. Helpers and the bones of an IK limb cannot be listed.
- Several forms, shapes and warps that move the same place add up. If the bone has a `volume`, its push is added on top. For full control leave the volume out, or give the layers `"depth": { "offset": 0, "dome": 0 }`.
- Up to 256 points and 81 looks in one form, or 343 with three controls (7 x 7 x 7). Each look is kept for every vertex, so use a third control only for layers where it changes what the other two do. `woora forms` draws all looks on their grid, sheet by sheet for a third control, and `view --show forms` the points.

A key can also say where every single vertex of a written mesh (2.3) goes, and set channels of layers (2.16, and `.alpha`). Such a form has no `layers`, `points`, `bones`, `radius` and `mirror`:

```jsonc
"look": { "by": ["turn", "nod"], "keys": [
  { "at": [14, 0], "vertices": { "leg": [0, 0, 4, -6, 0, 0] }, "set": { "leg.alpha": -0.5, "cheeks.color": "#ff9090" } }
] }
```

`set` also works alone and for any layer. It is mixed between the looks like the vertices and is added to what clips and controls do, so a layer can fade in over a part of the range of a control.

Physics can move a form too, in two ways.

```jsonc
"bangs look": {
  "by": [{ "swing": "bangs" }, "nod"],         // how far the chain "bangs" swings. Alone it is "by": { "swing": "bangs" }
  "spring": { "freq": 3, "damping": 0.5 },     // optional, for any form: lag behind the values of by and overshoot a little
  "layers": ["hair front"], "points": { "tips": [841, 510] },
  "keys": [{ "at": [8, 0], "move": { "tips": [-6, 2] } }, { "at": [-8, 0], "move": { "tips": [6, 2] } }]
}
```

- **swing** is in degrees, clockwise as for `rot`: a hanging lock whose tip goes left on the screen swings by +. It is the turn of each link away from where the stiff chain would have it, averaged as directions. For a chain drawn straight that is how far the line from root to tip has turned. It is -180 to 180, and past a half turn it comes in from the other side.
- The stiff chain follows its parent and bends by `.rot`, so neither of these is a swing. Wind, gravity, inertia and `hang` are: a lock that hangs straight down from a head tilted by 10 swings by -10.
- It is read from the pose after physics, as it is drawn. So `mix` -0.5 halves it, and it is 0 with `mix` -1, with physics Off, and while the chain is off in the current outfit. It is not the channel `bangs.swing`, which makes the chain swing more or less.
- A form that reads a swing cannot list `bones`, as they are posed before the chain swings.
- **spring**: `freq` (0.25 to 12 Hz, default 3) and `damping` (0 to 3, default 0.5) mean the same as in chains. Every value of `by` gets the spring. Overshoot past the last key keeps the look of that key. Bones in `bones` lag along with the picture.
- `Settle` and `ResetPhysics` settle it as they do the springs of chains. With physics Hold it stays as far from the value as it is, and with Off it follows at once. Moving or turning the whole figure reaches it only through a chain that it reads, and a change of clothes does not set it off.
- `woora forms` also tells how far the clips and shakes make each such chain swing. Write keys for angles that it reaches. To show a look it bends the chain by `.rot` to that angle.

A face that turns: the far cheek and the features go the same way, the near side gets wider, and the outline must go far enough to keep the far eye inside. Move the chin less than the nose. Let the whole head shift a little too (`"drive": { "head.x": 0.35 }`), so that the hair at the back follows.

### 2.13 openings: mouths and eyes that open and shut

A mouth squashed shut as one picture gets thin lines and a flat tongue. An opening takes it apart, as a Live2D mouth is built: **lines that bend but keep their thickness**, a surface between them, and things inside that are uncovered and not squashed.

```jsonc
"layers": [
  ...
  { "name": "mouth open", "bind": "head", "mesh": 2, "hidden": true, ... },        // the dark inside, without an outline
  { "name": "tongue", "bind": "head", "clip": "mouth open", "hidden": true, ... },
  { "name": "lip lower", "image": "mouth.png", "bind": "head", "mesh": 1.5, "hidden": true, ... },
  { "name": "mouth", "bind": "head", "mesh": 1.5, ... }                             // the line of the shut mouth
],
"controls": { "talk": { "range": [0, 1], "drive": { "mouth open.alpha": 20, "tongue.alpha": 20, "lip lower.alpha": 20 } } },
"openings": {
  "lips": {
    "by": "talk",                      // one or two controls or channels, such as ["talk", "happy"]
    "upper": { "mouth": [[829, 561], [842, 563], [854, 561]] },        // layer: where its line runs in that picture, as drawn
    "lower": { "lip lower": [[829, 561], [842, 563], [854, 561]] },
    "fill":  { "mouth open": { "upper": [[825, 556], [842, 553], [858, 556]], "lower": [[825, 556], [842, 568], [858, 556]] } },
    "inside": { "tongue": "lower" },   // goes along with the middle of this line, in one piece
    "keys": [
      { "at": 0, "upper": [[829, 561], [842, 563], [854, 561]] },      // one line alone: shut
      { "at": 1, "upper": [[825, 556], [842, 553], [858, 556]], "lower": [[825, 556], [842, 568], [858, 556]] }
    ]
  }
}
```

- Two things are said apart: **where a line runs in its own picture**, and, in `keys`, **where the lines of the opening are** at each value. So a lip that is drawn shut goes together with an inside that is drawn open, and it does not matter at which value a picture was drawn.
- Lines go from left to right as smooth curves. They may have different numbers of points and different lengths: what is at one share of the way across stays there.
- A layer of `upper` or `lower` bends along its line and gets longer or shorter, never thinner. Draw it as a line alone. What is drawn together with the outline is squashed with it.
- A layer of `fill` is stretched between the lines. Let it end under the middle of the lines, so that they cover its edge. Shut, it has no height.
- A layer of `inside` needs `"clip"` with a layer of `fill`, not `outside` of it. Teeth of the upper jaw go with `"upper"`.
- `keys` needs one at 0. With two controls a missing combination is the sum of its row and column, as in forms, added up as lines. Between two keys the lines move evenly and keep their thickness, also where they turn a lot. A key in the middle, such as 0.5, gives a mouth that is half open its own shape.
- `spring` and a `by` that reads a swing work as in forms (2.12), and other forms, shapes and warps of the same layers add up. `woora forms` and `--show forms` show openings too.
- An eye is the same: the upper lashes are `upper`, the lower ones `lower`, the white is `fill`, and the iris can stay clipped by the white without being listed, so that it keeps its place.
- An eye drawn **from the side** does not hang between two corners. Only the corner towards the ear is one. The other end is the upright front of the eyeball, and the lid swings about the corner like a visor: in `keys` its front end goes down along that front to the lower lid, and the corner comes down about half as far. Give 0.5 a key whose front end bulges a little forward, round the ball. Keep the shut line nearly straight, not the curve of the lower lid: a line that climbs steeply to the corner looks wrong. Between front and side, go part of the way.
- The end of a lash that shows through the hair is often painted on the picture of the hair, where it stays behind the corner when the eye shuts. Move it to a layer of its own in front of the hair, and list that under `upper` too, with the same line as the lashes.
- A mesh of 1 to 3 px suits a small mouth. `check` warns when a mesh is too coarse for its line or a line is not in its picture.

### 2.14 faces: expressions by name

Expressions are chosen by name, like outfits. The drawings can come from a facial sheet, one picture with a grid of faces, eyes or mouths, without cutting it up.

```jsonc
"layers": [
  ...
  { "name": "mouth",       "image": "mouths.png", "grid": [4, 2], "cell": 1, "at": [816, 545], "bind": "head" },   // the cell at the top left
  { "name": "mouth smile", "image": "mouths.png", "grid": [4, 2], "cell": 2, "at": [816, 545], "bind": "head" },
  { "name": "mouth angry", "image": "mouths.png", "cell": [100, 0, 50, 30], "at": [816, 545], "bind": "head" }     // or a rectangle of the sheet
],
"faces": {
  "face": {                          // a group. One expression of each group shows at a time
    "fade": 0.2,                     // optional: seconds a change takes. Default 0.2
    "blink": "blink",                // optional: the control that shuts the eyes while drawings change
    "options": {
      "neutral": ["mouth"],          // a list alone is what to show
      "smile": { "show": ["mouth smile"], "set": { "happy": 1 } },
      "angry": { "show": ["mouth angry"], "hide": ["blush"], "set": { "browR.rot": 12, "puff": 0.4 } }
    }
  }
},
"clips": {
  "greet": { "length": 3, "faces": [[0.4, "smile"], [2.4, "neutral"]], "tracks": {...} }
}
```

**A cell of a sheet**
- `grid` is `[columns, rows]`, and `cell` counts from 1 at the top left, to the right and then down. Without a grid, `cell` is `[x, y, width, height]` in pixels of the sheet. If the sheet cannot be divided evenly, some cells are a pixel larger.
- Such a layer is in every way like one whose picture is a file with only that cell. `at` is where the top left corner of the cell goes, so drawings that sit alike in their cells get the same `at`. An atlas holds only the cells in use, each once.

**Expressions**
- `show` and `hide` mean the same as in `skins` (2.8): a layer listed in the `show` of any expression is visible only with that expression, and `hide` wins. Do not mark it `hidden`.
- `set` holds controls, shapes, warps and channels at values, which are added to what the clip does, as with `Set`. The value of a control stays inside its `range`.
- `neutral` is the expression at the start, in every group. Without an option of that name it is the picture as drawn. `default` names another one to start with.
- Groups such as `eyes` and `mouth` are independent. A name that several groups have changes all of them.

**Changing**
- Values go over from one expression to the next during `fade`. **Drawings do not cross-fade: they change half way through it.** An alpha under `set` does fade, which is right for a blush but not for a mouth.
- With `blink`, the control goes to its highest value over the last 0.1 s before the drawings change, stays there for 0.05 s and goes back over 0.2 s. It does nothing when no drawing changes or `fade` is 0.
- In code: `skel.Face("smile")`, or `skel.Face("wink", "eyes", fade: 0.1f)` for one group. It shows from the next `Update` and stays until it is changed. `Face("neutral")` makes every group neutral, and `Face(null)` leaves the expression to the clips. `skel.FaceNow()` is the name of what is drawn now.

**In a clip**
- A key is `[time, expression]` or `[time, expression, fade]`, and holds until the next. `{ "eyes": "wink" }` in place of the name speaks to one group. `null` gives the expression back to the lane below, or to the default.
- The change begins at the time of the key and is over before the next key of the group. Before the first key, a loop has the expression of its last key, and a clip that does not loop has no say.
- The picture at a time is the same whether it was played up to or jumped to, and loops close.
- The game's `Face` covers the clips. Among clips, values are shared out like those of tracks, and for drawings the highest lane with a say decides, as with `order` (2.6.3). An expression takes the place of the one below also in a lane played with `add`. When one clip replaces another, the drawings change half way without a blink.

### 2.15 lattices: nested grids

A lattice lays a grid of handles over the picture. Moving handles bends everything inside, smoothly. Lattices can be nested, like warp deformers in Live2D: a small one for the mouth rides on a large one for the head.

```jsonc
"lattices": {
  "head box": {
    "by": "turn",                      // one to three controls or channels, as in forms
    "box": [700, 330, 280, 290],       // [x, y, width, height] in the picture
    "size": [4, 4],                    // cells across and down, 1 to 16. Default [4, 4], which has 5 x 5 handles
    "layers": ["face", "nose"],
    "bones": ["bangs"],                // optional: bones and chains whose root goes along
    "mirror": true,                    // optional: the other side of the first control, left and right swapped in the box
    "keys": [{ "at": 14, "move": { "*,0": [10, 0], "*,4": [-10, 0], "2,2": [0, 3] } }]
  },
  "mouth box": {
    "by": "talk", "in": "head box",    // goes into that one
    "box": [800, 535, 84, 50], "size": [3, 2], "layers": ["mouth", "lip lower", "mouth open", "tongue"],
    "keys": [{ "at": 1, "move": { "0,*": [-8, -6], "3,*": [8, -6] } }]
  }
}
```

- A handle is `"column,row"`, counted from 0 at the top left. `*` is for all of them: `"0,*"` is the left edge, `"*,*"` the whole lattice. Moves that meet in one handle add up.
- A layer is in one lattice, and through `in` in all those around it. The innermost bends first, and the next one takes each place from where it is by then. So the inner keys are written for the picture as drawn, whatever the outer one does.
- Each handle goes exactly where it is told, and a smooth curve runs between them, without creases. What is even stays even: a stretch or a slant stays straight. Beyond the box everything moves as much as the nearest edge, so let the box hold its layers.
- `by`, `spring`, missing combinations of controls, and `{ "swing": chain }` work as in forms (2.12). Several looks on the same place: give each control its own lattice with the same `box` and nest them.
- A layer that hangs from a listed bone must not be listed too, also not in an inner lattice: it would move twice. A lattice that reads a swing cannot move bones.
- Use forms to say where named places such as the chin go, and lattices to bend an area as a whole or in steps from large to small. Both may act on one layer: forms, shapes and warps first, then lattices.
- `--show forms` draws the bent grid with the names of its handles, and `woora forms` every look. `check` warns when the mesh of a layer is too coarse for the cells.

### 2.16 Channels of a single layer

Besides `.alpha` every layer has the channels below. They need no bone, and keys, controls, `Set` and faces can use them like any channel. 0 is the picture as drawn.

| Channel | What |
|---|---|
| `moveX`, `moveY` | place, in px |
| `spin` | turn, in degrees clockwise |
| `scaleX`, `scaleY` | size: 0.5 is 50% larger, -1 nothing, -2 mirrored |
| `skew` | slant, in degrees to the right at the top |
| `color` | multiplies the colours. `"#ffffff"` is as drawn, `"#000000"` black |
| `glow` | is added to the colours. `"#000000"` is as drawn, `"#ffffff"` all white |

```jsonc
{ "name": "star", "at": [640, 300], "bind": "head", "pivot": [700, 360] }     // layer. pivot: what it turns and scales around. Default: the middle of its picture

"tracks": {
  "star.spin": { "keys": [[0, 0], [0.8, 360, "outBack"]] },
  "star.glow": { "keys": [[0, "#000000"], [0.2, "#664400", "outQuad"], [1, "#000000"]] },
  "body.glow, arm.glow": { "keys": [[0, "#ffffff", "outCubic"], [0.15, "#000000"]] }           // a flash when hit
}
"hot": { "range": [0, 1], "drive": { "cheeks.color": "#ff9090" } }                            // control: at 1 this colour
```

- The layer is scaled, then slanted, then turned about `pivot`, then moved. Its own warps, shapes and forms come before that, lattices and bones after it. `pivot` stays a place of the picture as drawn.
- `color` and `glow` take `"#rrggbb"` in the places where other tracks have numbers: in `keys`, `base`, the `shape` of a `pulse`, and in `drive`. They stand for the three channels `r`, `g`, `b` (-1 to 0) and `glowR`, `glowG`, `glowB` (0 to 1), which can also be used one at a time, for `wave` or `noise`.
- The result is colour x `color` + `glow`, from 0 to 1. The alpha stays. When several sources change one channel, they add up.
- Neighbouring layers with different colours are separate draw calls on the web, but not in Unity.

### 2.17 hair: chains that move as one mass

Chains swing each by itself, so long hair made of three of them tears into three ropes. A mass moves them together, keeps their roots on the head and can keep them off the face. Use it for hair and for skirts. Single ribbons, cords and a few loose locks stay plain chains.

```jsonc
"hair": {
  "back":  { "chains": ["backR", "backC", "backL"], "feel": "long light silky" },
  "locks": { "chains": ["lockR", "lockL"], "feel": "silky", "avoid": [[841, 500, 90, 105]] },
  "skirt": { "chains": ["hemR", "hemC", "hemL"], "feel": "cloth stiff", "freq": 2 }
}
```

- **chains**: one or more, all with the same parent. A chain belongs to one mass at most. Its `spring` keeps only `gravity` and `stretch`; `check` warns about other keys there, since they do nothing.
- **feel**: words, in any order. They only multiply or add to the numbers below, and `info` shows what they came to.
- **avoid**: ellipses `[x, y, rx, ry]` on the parent, for example the face. A chain whose root is left of the middle does not come further into it from the left than it is drawn, and the same on the right. Chains may hang in front of the ellipse as drawn.
- Any number beside `feel` wins over the words:

| Key | Default | Range | Meaning |
|---|---|---|---|
| `freq` | 1.35 / √(length of the chains ÷ length of the parent bone) | 0.05 to 12 | how fast the whole swings, in Hz. The parent is taken for the head; for a skirt on a long body bone give it yourself |
| `damping` | 0.3 | 0 to 3 | 0 swings on, 1 stops at once |
| `swing` | 0.85 | 0 to 20 | how far it lags when the parent moves |
| `hang` | 0.35 + 0.25 × the same ratio, at most 0.85 | 0 to 1 | at the tip: 1 hangs down when the head tilts, 0 follows the head. The root always follows |
| `together` | 0.75 | 0 to 1 | 1: all chains alike, 0: each by itself, a little faster or slower than the next |
| `open` | 0.3 | 0 to 4 | how much it spreads when it falls or swings |
| `reach` | 50 | 1 to 80 | the farthest a link bends from its place, in degrees. It slows down on the way there |
| `wind` | 8 | -90 to 90 | degrees the tip bends at wind 1 |
| `air` | 1 | 0 to 4 | how much it trails while the parent moves along steadily |

| Word | What it does |
|---|---|
| `long` / `short` | `freq` × 0.85 / `freq` × 1.2, `reach` × 0.7 |
| `heavy` | `freq` × 0.9, `swing` × 0.8, `damping` + 0.06, `wind` × 0.6, `open` × 0.6, `hang` + 0.1 |
| `light` | `swing` × 1.15, `wind` × 1.7, `air` × 1.5, `open` × 1.5 |
| `silky` | `damping` − 0.06, `together` + 0.13 |
| `stiff` | `freq` × 1.5, `swing` × 0.6, `hang` × 0.3, `reach` × 0.5, `open` × 0.5 |
| `bouncy` / `calm` | `freq` × 1.15, `damping` × 0.55, `open` × 1.4 / `damping` + 0.2, `swing` × 0.8 |
| `tight` / `loose` | `together` + 0.2, `open` × 0.4 / `together` − 0.3, `open` × 1.3 |
| `cloth` | `together` + 0.15, `damping` + 0.08, `air` × 1.6, `open` × 1.6 |

The chains keep their names, bones and channels (2.2). The whole mass listens to the mean of `freq`, `damping`, `swing` and `wind` of its chains, so set them on all of them; `rot` and `mix` act on one chain.

The mass swings in three shapes: to one side, an S and a ripple, each a spring of its own. Everything 2.2 and 4 say about rest, jumps, `Physics` and clothes holds for it too. Chains that clothes switch off leave the others undisturbed.

### 2.18 paths: bones that follow a curve

Bones lie on a curve and slide along it: a snake, a tentacle, a tail that is bent by a few handles, the links of a tank track, a cart on a rail. For a tail that only trails behind, a chain (2.2) is enough.

```jsonc
"paths": {
  "way": {
    "points": [[120, 400], [260, 340], [420, 410], [560, 350]],   // places of the picture that the curve goes through, 2 to 64
    "bind": ["hips", "hips", "sway", "reach"],                     // what carries the points. Here a bone for each
    "bones": ["tail1", "tail2", "tail3", "tail4"],                 // each the child of the one before. Or one bone: ["cart"]
    "closed": false, "rotate": "chain", "stretch": 0, "mix": 1     // the defaults
  }
}
"way.slide": { "keys": [[0, 0], [2, 0.3, "inOutSine"], [4, 0]] }  // a track in a clip
```

- The curve is smooth and goes through every point. With two points it is a straight line. With `closed` it goes back to the first point, which needs at least three points; do not repeat the first one.
- **bind** is one bone for the whole curve, a list with one bone for each point (a link such as `f_2` of a chain too), or `{ base, chains, limb, zones, fade }` as in areas (2.10), with an optional `depth`. When those bones move, the curve bends and the bones on it go along.
- **In the picture nothing moves.** Each bone keeps the distance and the angle to the curve that it was drawn with, so the rest pose is the same with the path on or off. Draw the curve through the pivots of the bones: what lies beside it swings out in every bend.
- **rotate**: `chain` points each bone at the next one, so that a limb stays in one piece. The last one points at its `tip`, or along the curve if it has none. `along` turns each bone with the curve at its pivot. `keep` leaves the turn to the bone's own `rot`. The default is `chain` for several bones and `along` for one. With `chain` and `along` the bone's own `rot` is overridden to the degree that the path is on.
- **stretch** (0 to 2): when the curve gets longer or shorter, the bones keep their distances in px, counted from its start. With `stretch` they spread or bunch up with it, up to `1 + stretch` times and down to the inverse, and their pictures lengthen along the bone by as much. Bones hanging from them keep their size. With `keep` only the places change.

| Channel | What |
|---|---|
| `way.slide` | how far all bones are moved along the curve, as a share of its length: 0.5 is half of it, 1 once round a closed one |
| `way.spacing` | adds to the distances between the bones, counted from the first: 0.2 is a fifth more, -1 all in one place. Only with several bones |
| `way.mix` | adds to `mix`. At 1 the bones are on the curve, at 0 they move by their own channels, between them in between |

- The way is measured along the curve, so an even `slide` is an even speed, also in bends.
- Past an end of an open curve the bones go straight on in the direction it has there. `check` tells when this happens in a clip. On a closed one they go round.
- In a looping clip, `slide` of a closed curve may end a whole number away from where it begins: `"keys": [[0, 0], [6, 1]]` is one round in 6 seconds. While such a clip is blended into another one, or when a control drives it, the end of the round is a jump. If that can happen, count on with `Set("way.slide", ...)` from the game.
- The `x` and `y` of a bone on a path are overridden to the degree that the path is on, and its `sx` and `sy` stay. A bone follows one path only. It cannot be a link of a chain, a helper or part of an IK limb, forms and lattices cannot move it, and it can have a volume.
- Chains with their springs, helpers, limbs and other bones can hang from bones on a path. An IK limb can reach for one, and helpers can follow one. Chains and helpers can carry the curve. The order of writing does not matter. What hangs from the bones on a path or follows them cannot carry its curve: such a cycle is an error.
- With the name of a path in the `with` of an outfit (2.8), its bones move by their own channels while it is not worn.
- `view --show paths` draws the curve with a bar at its start, its points as rings and the bones as dots. `info` gives its length, the channels and where each bone lies on it.

### 2.19 outfit files: clothes from another file

Clothes that come after the character, such as downloaded content or things from a shop, can be in a file of their own, with its own pictures and its own atlas. A game adds the file to the rig while the character is playing, and `rig.json` does not change. Clothes that ship with the character belong in the rig (2.8).

```jsonc
{
  "wooraOutfit": 1,                 // in place of "woora": 1
  "name": "party",                  // the game takes the outfit off again by this name
  "images": "layers",               // a folder next to this file

  "chains": { "capeC": { "parent": "body", "path": [[320, 275], [320, 500]], "bones": 4 } },
  "layers": [
    { "name": "cape", "behind": "legs", "at": [180, 262], "bind": { "base": "body", "chains": ["capeC"] } },
    { "name": "stripes", "front": "body", "at": [196, 310], "bind": "body", "clip": "body" }
  ],
  "skins": {
    "outfit": { "options": { "party": { "show": ["cape", "stripes"], "with": ["capeC"], "hide": ["coat"] } } }   // one more option for a group of the rig
  }
}
```

- The result is the rig that it would be with all of this written into `rig.json`. What the file says is read in the same way, in the same pixels of the same canvas, and may name the bones, layers and controls of the rig.
- **Allowed**: `bones`, `helpers`, `chains`, `ik`, `paths`, `hair`, `warps`, `shapes`, `forms`, `openings`, `lattices`, `controls`, `areas`, `points`, `clips`, `layers`, `skins`, `faces`, `notes`. Not `canvas`, which is that of the rig.
- **Layers** say their place in the drawing order with `behind` or `front` and a layer of the rig, of an outfit loaded before, or written earlier in the file. Several in the same place lie as they are written, from back to front, and those of an outfit loaded later lie in front. When an `order` key (2.6.3) of the rig moves a layer, the layers put next to it go along.
- **skins and faces** can bring new groups, or more options for a group that is there. To a group of the rig they add only `options`; its `default`, `fade` and `blink` stay. If two outfits bring the same group, it has the options of both and the `default` of the first.
- **It only adds.** A name that is there already is an error. So is anything that would change the figure by itself: warps, shapes, forms, openings and lattices act on layers and bones of the outfit, and `hair`, `ik` and `paths` on its own chains and bones. A lattice may be put `in` one of the rig, limbs may reach for bones of the rig, and bones of the rig may carry a path. An option may `hide` any layer, but not `show` one that is always visible in the rig, or have a bone in `with` that always moves: they would be gone while something else is worn. Clips and controls of the outfit may move the rig.
- A layer may be cut with `clip` by a layer of the rig, inside it or `outside` of it. The two are then on different atlas pages, so Unity cuts with the stencil (section 4).
- What is in no option is there as long as the outfit is loaded.
- Errors name the outfit and the place in its file: `party: layers[0].bind`.
- An outfit may use what an outfit loaded before it has brought. The earlier one then cannot be taken off first.

`examples/bear/party` is one for the bear: `woora view examples/bear/rig.json --with examples/bear/party/outfit.json`. How a game loads it is in section 4.

### 2.20 cut: layers that a game cuts

A game can cut any layer while it plays, such as hair under scissors: `Cut("hair front", x, y, x, y, ...)` in section 4. The mesh is cut along the stroke, as the layer is bent at that moment. Nothing has to be written for this. What `cut` adds to a layer is how the cut looks and which part stays.

```jsonc
{ "name": "hair front", "bind": { "base": "head", "chains": ["bangs"] }, ...,
  "cut": { "ink": [840, 432], "width": 4, "root": [640, 120] } }   // places in canvas pixels. All may be left out
```

- **ink** is a place in the outline of this layer. A line of the colour found there goes along the cut, `width` px wide (default 5), as far as the picture reaches. Without `ink` the cut is bare, which suits pictures without an outline.
- **root** is a place in the part that stays. Without it, the part that hangs nearest the first bones stays: with chains that is where the hair grows. Of parts that hang about as low, as in a layer on one bone, the larger one stays, so write `root` for a layer without chains.
- A stroke that ends inside makes a slit, and strokes that meet cut through together. One that closes cuts a hole.
- What comes off keeps the bend it had, falls to the lower edge of the canvas (or to `Floor`), lies down there, and stays until `Sweep()`. It is drawn at the place of its layer, and goes and fades with it. What stays moves on as before, with its physics, warps, shapes, forms and tucks.
- Layers with `"clip": "hair front"` are cut along with it, and what comes off takes them along. Those cut by `outside` are not.
- The stroke is taken in the pose of that moment. Collect the places while the finger moves and cut when it lifts: a stroke given in bits meets a figure that has moved on between them.
- `Uncut()` takes back the last cut, up to 64 of them. `Mend()` makes a layer whole again and forgets its cuts. A cut belongs to the one figure and is not saved, and it stays when an outfit is loaded or taken off.
- Right after a cut `Rig` and its layers are other objects, and `MeshVersion` has gone up.
- `check` warns about an `ink` where the picture is not solid, and about a `root` outside of it. Pack the atlas again after adding `cut`.

Try it: `woora view danmu/rig.json --cut "hair front,hair side R,hair side L:280,650,540,670" --after 0.3`

### 2.21 Grabbing a layer

A player can grab any layer and bend it at runtime: `Grab`, `Drag` and `Drop` in section 4. Nothing is written for this in the rig.

- **What a chain carries bends**: the links from the root to the hand turn as little as they must to keep the place under the hand, and the lock keeps its length, but for 12% when the hand is out of reach. What hangs below the hand goes on swinging. Other chains of the layer within the radius come along a little.
- **Everything else gives way like rubber** within `radius` canvas pixels (an eighth of the canvas when left out), most under the hand, and at most 0.45 times the radius, so that nothing folds. A layer on one bone does not turn its bone: for an arm that follows a finger use `MoveTo` (2.7).
- `Grab` takes the layer at a place of the canvas, or within 1.5% of the canvas from it, since a finger is wider than a lock of hair. It returns a number that identifies the hand, or 0 when nothing is there. `null` takes what is in front. Give several names for things that belong together, such as a cheek and the blush on it. Layers clipped into them come along. Several hands can hold at once.
- `Drop(hand)` lets it swing back. `Drop(hand, true)` keeps the bend: the chain has its place of rest there now, swings around it and moves with the figure. Curling, parting and pinning hair are made of this. `Unbend()` takes back the last kept bend, and `Unbend(true)` all. 64 are kept at most, after which the oldest goes back.
- Bends belong to the one figure and are not saved. They stay when it is cut and when an outfit comes or goes. A hand whose layer goes, or is cut off under it, no longer holds anything, and `Drag` returns false. Pieces that have come off are picked up with `Pick` (2.22).

Try it: `woora view danmu/rig.json --grab "hair side R,hair front:450,790,230,700"`

### 2.22 Welding layers together

`Weld` (section 4) joins two meshes while the figure plays: any layer onto any other, wherever the two overlap at that moment. Nothing is written for this in the rig.

- `Weld("ribbon", "hair back")`: from then on the first layer goes where the second one goes, with everything that is clipped into it. It moves and turns as one, and near the weld it bends with what is under it. Its own bones, physics, warps and forms go on as well. Welding moves nothing at first, whatever the pose.
- `Weld("cuff", "hand", 40)`: with a **fade** only what lies up to 40 canvas pixels from the weld follows, and the rest stays with its own bones. This closes the seam between two parts that move by themselves.
- A fourth argument, x, y pairs in canvas pixels, is a **seam**: only there the two are joined, at the nearest places within 5% of the canvas. Use it when they overlap over a wide area, such as hair on a face.
- Layers that only nearly touch, up to 1.5% of the canvas, keep the gap they have. If they are further apart nothing is welded, and it returns false.
- A layer can be welded onto several, and another layer onto it, but never onto something that follows it.
- **Pieces that were cut off** (2.20) are welded by hand: `Pick(x, y)` takes one up, `Drag` and `Turn` hold it, `Weld(hand, "hair front", "hair back")` fixes it to whichever of these it covers most of, or without names to the layer it was cut from. False when it lies on none, and the hand still holds it. `Drop(hand)` lets it fall. A welded piece is not swept and cannot be picked up; it is drawn at the place of the layer that it was cut from.
- `Unweld()` undoes the last weld, `Unweld(true)` all, and `Unweld("ribbon")` those of one layer. A layer goes back to its place in 0.3 s, and a piece falls. `Uncut()` takes back a cut together with the welds of its pieces.
- Only the drawn mesh follows: bones, areas and points of the welded layer stay with their own bones. Drawing order stays as it is, and the two remain two layers. Welds belong to the one figure and are not saved. They stay when an outfit comes or goes. If all the places of a weld are cut off the layer under it, what it held goes back, and a piece falls.

Try it: `woora view danmu/rig.json --weld "ribbon:hair back" --grab "hair back:960,640,1180,560"`

## 3. Order of computation

Each step (1/120 s) does the following.

1. Evaluates the clips to get the values of controls and channels. On each lane the clips that are changing over are blended, and the lanes are stacked from the lowest up. What `Set` and the expressions hold is added. Whatever is off in the current outfit loses its channel values.
2. Finds where each form is on its grid, taking one step of its `spring` if it has one, then computes bone matrices, parents first. A form first moves the pivots it lists. If the parent has a volume, the child's pivot is pushed along with it.
   A helper is computed after every bone it follows. The order is: position and scale of `react` → `bend` → `place` → `spring` → `rotate` → `aim` → angle of `react` and its own `rot`.
3. For an IK limb, computes the target first, then the angles and the lengthening of both bones together when the first bone's turn comes. Children of a lengthened bone inherit its position but not its size.
   For a path (2.18), computes the bones that carry the curve first, then the curve and the places of all bones on it when the first bone's turn comes. Each bone then turns, parents first.
4. Integrates the angle and length of every chain bone. The target angle is `(1 − hang) × parent angle − hang × figure angle + rot`, and the pivot's velocity and acceleration, wind and gravity come in as forces. Length is the same spring under the force along the link. Wind and gravity are relative to the screen. Forces are divided by the **length of the whole chain**, not of the link; divided by the link, they would be amplified like a whip toward the tip. Anything too stiff or too strong to follow in one step is weakened while keeping its resting place, so no allowed value diverges. With `root`, `hang` is less and the spring stiffer toward the root. Chains in a mass (2.17) skip all this: when the first of them comes up, the mass takes one exact step of each of its springs and places all links.
5. Takes the step of the springs of forms that read a swing, now that the chains have their place.

When drawing, the position of each vertex is found in the order **warps, shapes, forms and openings → the layer's own movement (2.16) → lattices, innermost first → volume push → weighted sum of bones**. Springs, also those of forms, are drawn between their last two steps, and a form without a spring reads the swing of the chain as it is drawn.

Chains and soft masses switched on by a change of clothes are placed at rest in that pose before the next step begins.

## 4. Runtime API (C#)

```csharp
var rig  = Rig.Load(jsonText, imageAlphaLoader);  // on failure rig.Issues holds every problem
var skel = new Skel(rig);
skel.Event += e => Sound(e.Name);                 // events of a clip (2.6.1). Ended: when a clip that does not loop has ended
skel.Play("idle", fade: 0.3f);                    // lane and add put clips on top of each other (2.6.2). Also Stop, Strength, PlayingOn
skel.Set("blink", 1f);                            // added on top of the clip
skel.Set("body.glow", "#ffffff");                 // a colour (2.16). null releases it
skel.Cover("blink", 1f);                          // hides what the clips do with it, 0..1, so that Set takes its place. 0 gives it back
skel.Update(deltaTime);
skel.Moved(dx, dy)                                // pixels the figure itself moved along its own axes. Hair lags. More than 500 px in one Update counts as a teleport
skel.Turned(degrees, x, y)                        // degrees the figure itself turned clockwise about (x, y) on the canvas. Bone angles stay;
                                                  // hair lags, then hangs toward the bottom of the screen. More than 90 degrees in one Update counts as a teleport
skel.Settle(time)                                 // places lane 0 at that time with physics at rest. The angle of the figure is kept
skel.ResetPhysics()                               // keeps the time and puts physics at rest in the current pose. For after a teleport or reappearing
skel.Physics = SkelPhysics.Hold                   // Run is the default, Hold freezes the current shape and follows the parent, Off is stiff like mix -1. No jump when going back to Run
skel.MoveTo("footR", x, y)                        // moves a bone's pivot to canvas coordinates
                                                  // to pin a bone that the clip moves too, every frame: Update(dt), MoveTo, Update(0)
skel.OutOfReach(ik)                               // pixels by which the target is out of reach. With stretch, what is missing even at full length
skel.Lengthened(ik)                               // how much longer it is. 0 is the original length, 0.5 is 1.5 times
skel.Wear("outfit", "casual")                     // null or "none" takes it off. Bones and physics that come with it follow at the next Update
skel.Tuck("top", true)                            // into the trousers, whichever was put on first. false: over them, null: as they were put on (2.8.1)
skel.Cut("hair front", 280, 650, 540, 670)        // along x, y, x, y, ... of the canvas (2.20). Gives how many pieces came off. Several layers: Cut(new[] { "a", "b" }, ...)
skel.Uncut(); skel.Mend("hair front"); skel.Sweep()  // take back the last cut; whole again (no name: every layer); away with the pieces. Also Cuts, Pieces, Floor
float[] low = skel.Reach(new[] { "hair front", "hair back" }, 400, 500)   // how far down they reach now at these x, NaN where there is nothing: how long the hair is. skel.Covers("hair back", x, y): whether it is there
int hand = skel.Grab("hair front", 450, 790)        // take hold at a place of the canvas (2.21). 0: nothing there. null: whatever is in front. Also Grab(new[] { "a", "b" }, x, y, radius)
skel.Drag(hand, 230, 700); skel.Drop(hand)         // pull, and let go. Drop(hand, true) keeps the bend, Unbend() takes it back. Also Hands, Bends
skel.Weld("ribbon", "hair back")                  // the first follows the second where they meet now (2.22). A fade: Weld("cuff", "hand", 40), a seam: Weld(a, b, 0, new[] { x, y, x, y })
int piece = skel.Pick(400, 1200); skel.Turn(piece, 30); skel.Weld(piece, "hair front")   // a piece that was cut off, moved with Drag. Also Unweld(), Welds
skel.Worn("outfit"); skel.Visible(layer); skel.Active(bone) // Active: whether a bone, IK or path moves in the current outfit
skel.PathPoint(path, 0.5f, out x, out y, out angle) // a place on a path (2.18) by its share of the length. PastEnd(path): px by which a bone is past an end
skel.Face("smile")                                // an expression (2.14). Also one group and a time: Face("wink", "eyes", 0.1f). null leaves it to the clips
skel.FaceNow()                                    // the expression that is drawn now. With several groups, name one: FaceNow("eyes")
skel.Vertices(layer)                              // array of xy in canvas pixels
skel.DrawOrder; skel.OrderVersion                 // layer numbers from back to front. OrderVersion grows with every change
skel.Hit(x, y)                                    // name of the topmost area there, or null. For one area: Inside("head", x, y)
skel.Area("head")                                 // array of xy of the outline
skel.Point("hand", out x, out y, out angle)       // place and direction of an attachment point

var more = rig.With(outfitText, outfitAlphaLoader); // a new rig with an outfit file (2.19). The old one stays as it is. Problems are in more.Issues
if (more.Ok) skel.Swap(more);                     // goes on with that rig, without a jump
skel.Swap(skel.Rig.Without("party"));             // and without the outfit again. Rig.Outfits lists those that are in
```

`Swap` carries everything over by name: clips on every lane with their times and fades, `Set`, what is worn, expressions, and the springs of chains, hair, helpers and forms. Listeners stay, and no event is lost or told twice. What is new starts as in a new figure, its springs at rest. What is gone is let go: a clip stops at once, a group that wore something of the outfit wears its default, and an expression goes back to the clips. If a clip of the outfit moves the body, `Stop` it with a fade before taking the outfit off. Layers, bones and the like have other numbers and are other objects afterwards, so look them up in `skel.Rig` again.

`With` reads the whole rig again, which takes some milliseconds to some tens of them. It only reads, so another thread can do it while the figure moves.

### Unity

The `unity/` folder is the package as it is. The core source is inside it, and the command line builds the same files.

1. Put `"com.woora.runtime": "https://github.com/zaffre001/woora.git?path=/unity#v0.7.1"` in the project's `Packages/manifest.json`. The part after `#` is the release. To use a copy on the disk, write `"file:<path to the unity folder>"` instead. Unity adds its Burst package by itself.
2. Copy `rig.json` and the layer folder under `Assets`. The files made by `woora atlas` can go in instead of the layers.
3. Select `rig.json` and choose **Assets > Woora > Make Prefab**. If the layers are there, the atlas is packed anew. Running it again keeps the values set on the prefab. In batch mode, use `-executeMethod Woora.EditorTools.SkelImport.FromCommandLine -wooraRig Assets/Name/rig.json`.

On the prefab's `SkelPlayer`, call `Play("idle")`, `Set("blink", 1)`, `Wear("outfit", "navy")` and `MoveTo("footR", world position)`. If you change `rig` while playing, call `Build()`. The origin is the bottom centre of the canvas. Set what is worn at first in `outfits` in the inspector, and the first expression in `faces`, which covers those of the clips; `Face("smile")` changes it. In Unity, `SkelPlayer.Cut("hair front", from, to)` takes places in the world. `Grab`, `Drag` and `Drop` of `SkelPlayer` do too. `Weld` and `Pick` are there as well.

- **Lanes**: `Play("wave", 0.2f, lane: 1)`, `Stop(1)`, `Strength(1, 0.5f)`. Without a time, `Play` and `Stop` take 0.2 s.
- **Events**: connect `onEvent` in the inspector (it gets only the name), or listen to `Event` and `Ended` in code. Use those of `SkelPlayer`, not of `Skel`: they stay connected when the rig is built again.
- **Attachment points**: put `SkelPoint` on an empty object and enter the name of the point, and it is placed there, turned the same way, every frame. Make the sword its child, and move the child to set it off a little. It need not be a child of the figure, but if that figure itself rides on another `SkelPoint` (the sword of someone on a horse), it can be a frame late, so make it one. The same goes for `SkelArea`.
- **Hit areas**: `SkelArea` puts the outline of an area in a `PolygonCollider2D`. If you only need to know what was touched, call `player.Hit(world position)` without a collider.
- **Figures in a 3D scene**: put `SkelSort` on the camera, and figures cover one another by where their feet are on the ground. By itself Unity goes by the distance to the camera and the middle of the mesh, so a raised arm or a place at the side of the picture can change who is in front. It follows the camera as it turns. `up` is the direction away from the ground: `0, 1, 0`, or `0, 0, -1` for a 2D game seen from above, whose ground is the XY plane. The feet are the origin of the object, so leave it on the ground in a jump if the jump goes along the ground on screen. It sorts everything see-through that this camera draws, such as sprites and particles, too. `sortingOrder` still comes first. Tested with the built-in pipeline and the Universal Renderer of URP, not with URP's 2D Renderer.
- **Time**: bones and springs are worked out in `LateUpdate`, on the main thread. The vertices go to a job for each figure, compiled by Burst, and the mesh is filled just before the frame is drawn. To read the mesh earlier in the frame, call `Draw()`; `Advance(seconds)` fills it at once too.
  - Measured on an iPhone 17 Pro in URP, with danmu 1, 10 and 50 times on the screen, as large as they fit: 1.1, 2.7 and 3.0 ms a frame on the main thread and 1.5, 2.3 and 5.3 ms on the GPU, at a steady 60 frames a second. A phone runs its chip slower when there is little to do, which is probably why the times do not grow evenly. No slower phone has been measured. `tests/unity/test.sh iphone` measures it again.
- **Loading without a hitch**: `Build()` reads the rig and settles the springs on the main thread. To do that elsewhere, call `SkelPlayer.Prepare(rig, atlas, clip, at, warm)` on any thread (`Task.Run`), with the texts of the two files. It plays the clip from `at` seconds and lets the springs settle for `warm` seconds, or as long as the clip needs. Then add a `SkelPlayer` while its `rig` is empty, fill `rig`, `atlas`, `pages` and `shader`, and call `Show(prepared)` on the main thread. Each prepared figure is shown once. `outfits` and `faces` are not applied: give them to `Skel` afterwards.
- When the **drawing order** changes, the triangles of the mesh are rearranged. If layers cut with a stencil are separated by it, there are more draw calls.

- **Outfit files** (2.19): choose the file in the project and **Assets > Woora > Pack Outfit**, or run `woora atlas outfit.json`. In the game, `string name = player.AddOutfit(outfit, atlas, pages)` takes the two files as `TextAsset` or as text, and the pages as `Texture2D`; then `Wear` its options. `RemoveOutfit(name)` takes it away, and `AddedOutfits` lists what is loaded. A file that does not fit throws an `ArgumentException` with every problem, and the figure stays as it is. Added outfits stay when the rig is built again, but are not saved with the scene. The textures are yours: free them after `RemoveOutfit`. Each outfit has pages of its own, so it adds draw calls, and a layer cut by a layer of the rig is cut with a stencil (see Atlas).

When the object is moved or turned, hair lags, then hangs toward the bottom of the screen.

- `inertia` is how strongly movement is felt. It does not affect turning. To not feel turning, switch off `feelTurning`.
- Angles are measured in the world XY plane, assuming the camera looks along +z. Mirroring an upright figure (negative scale, 180 degrees about y) is not a turn. Mirroring it while tilted counts as a teleport.
- After a teleport, call `ResetPhysics()`; that move and turn are not felt. Choose `Run`, `Hold` or `Off` with `Physics`.

### Godot

`godot/addons/woora` is a GDExtension: the same core, compiled ahead of time to a native library, and a node, `WooraPlayer`. It works in the standard edition of Godot, without .NET. Tested with Godot 4.7.2 on an Apple Silicon Mac, with the Forward+, Mobile and Compatibility renderers, and on Linux (x64), Windows (x64, through ANGLE) and an Intel Mac with Compatibility, on computers without a graphics card. It asks for 4.4 or newer; in 4.4.1 the calls were tried, but not the pictures. Exports to the web are not supported, and neither are phones.

1. Unpack `woora-godot.zip` of a release (0.7.0 or newer) in the project, so that it has `addons/woora`. It holds the libraries for Windows (x64), Linux (x64) and macOS (Apple silicon and Intel), without the VTuber module. Or run `godot/build.sh` and copy `godot/addons/woora`: it needs the .NET 10 SDK and a C toolchain, builds for the computer it runs on, and the first time downloads Microsoft's ahead-of-time compiler from NuGet.
2. Copy `rig.json` into the project, with the output of `woora atlas rig.json -o <that folder>` beside it. The layer pictures are not needed.
3. Add a `WooraPlayer` node and choose `rig.json` as its `rig`. `atlas` is needed only when `atlas.json` is somewhere else. For sharp pictures when the figure is drawn small, switch on mipmaps in the import settings of the atlas page.

```gdscript
$Hero.play("idle")                                  # clip, fade = 0.2, lane = 0, add = false, ease = "". Also stop(lane, fade), strength(lane, value), playing(lane)
$Hero.set_control("blink", 1)                       # a number, a Color, or null to release it
$Hero.wear("outfit", "navy"); $Hero.face("smile")   # without an option or a name: take it off, leave it to the clips. Also worn(group), face_now(group)
$Hero.tuck("top"); $Hero.tuck("top", false); $Hero.tuck_as_worn("top")   # in, over, as they were put on (2.8.1). Also tucked(group)
$Hero.cut("hair front, hair side R", PackedVector2Array([from, to]))   # global places (2.20). Also uncut(), mend(layer), sweep(), pieces()
var hand = $Hero.grab("hair front", place); $Hero.drag(hand, place); $Hero.drop(hand, keep)   # global places (2.21). "": whatever is in front. Also unbend(all)
$Hero.weld("ribbon", "hair back", fade, seam); $Hero.weld_piece($Hero.pick(place), "hair front, hair back")   # (2.22). Also turn(hand, degrees), unweld(layer)
$Hero.clip_event.connect(func(name, value, clip, lane): print(name))     # and clip_ended(clip, lane)
$Sword.global_transform = $Hero.point("hand")       # an attachment point in the world, every frame
$Area2D/CollisionPolygon2D.polygon = $Hero.area("head")   # the outline of an area, in the figure's own space
$Hero.hit(get_global_mouse_position())              # the area on top there, or ""
$Hero.move_to("footR", place); $Hero.reset_physics()      # places are global; reset_physics after a teleport
$Hero.add_outfit("user://party/outfit.json")        # an outfit file (2.19). Gives its name, or "" if it does not fit. Also remove_outfit(name), added_outfits()
```

- The origin is the bottom centre of the canvas, and a pixel of the canvas is one unit. `modulate` tints and fades the figure, layer by layer. Children of the node are drawn in front of it.
- In the inspector: `clip`, `outfits` (`{"outfit": "navy"}`) and `faces` (`{"smile": ""}`, or with the group as the value) are what it starts with, and changing them in a running game changes the figure. `speed`, `inertia` and `feel_turning` work as in Unity. `physics` is 0 run, 1 hold or 2 off. The editor shows the start of the clip, standing still.
- The figure moves before `_process` of its own script and of its children. A script on the node may have its own `_process`.
- `add_outfit` takes the `atlas.json` beside the outfit file, or the one given as the second argument. `res://` and `user://` both work, and the pages need not be imported. Added outfits stay when the figure is built again.
- Nothing throws: a wrong name is an error in the output, and the call does nothing.
- Every way to clip has smooth edges and costs no draw call: the triangles are cut along those of the clipping layer. With `outside`, the parts beyond it are kept too, which takes the processor up to half a millisecond a frame for a large layer. Where the mesh of the clipping layer folds over itself, only one of its two sides cuts. `multiply` splits the draw calls as in Unity, and each `screen` layer takes two of its own. In a transparent viewport `screen` does not change the alpha, like `multiply` and `add`.
- The picture is that of the command line, except for a few pixels in ten thousand at edges. Lights do not affect it. With `hdr_2d` the colours mix in linear light and look a little different.

`godot/test.sh` draws the examples in Godot and compares them with `woora view`.

### Atlas

`woora atlas rig.json` gathers all layer pictures on one `atlas_0.png` (then `atlas_1.png` and so on) and writes `atlas.json`. It does not change the rig. Width and height are powers of two; otherwise Unity does not compress a texture with mipmaps. `--pot 0` packs tighter.

```jsonc
{ "wooraAtlas": 1, "pages": [{ "image": "atlas_0.png", "size": [2048, 1536] }],
  "images": { "face.png": { "page": 0, "at": [4, 4], "size": [401, 429], "grid": [17, 18], "cells": "ff3c…" } } }
```

- `woora atlas outfit.json` packs an outfit file (2.19) by itself, without its rig, into an `atlas.json` and pages of its own. Give it another folder than that of the rig. In code, `atlas.With("party", outfitAtlas)` puts the two together, the pages of the outfit after those of the rig; its pictures are then called `party:cape.png`, as in `Layer.Image`.
- `pad` pixels around each picture are left free, and transparent areas take the colour of the nearest opaque one, so no dark fringe appears at the edges.
- `cells` are the cells of the mesh grid that contain picture (one bit each, in hexadecimal). The first cell is the highest bit of the first digit. This lets Unity build the same mesh without reading the texture. When layers with different grids share a picture, it is packed once and the other grids go in `"layers": { "name": { "grid", "cells" } }`. A picture with `cut` (2.20) also has `solid`: the squares of 2x2 pixels in which it is to be seen, in the same way.
- A cell of a sheet (2.14) is listed under a name of its own, such as `mouths.png/4x2/5` or `mouths.png/100,0,50,30`.
- Visible layers are gathered in order into one mesh. With a one-page atlas, one figure is one draw call.
- For `clip`, the mesh of the cutting layer carries the coordinates of the cut layer, and the shader multiplies the alpha. If the cut layer is on the same page, is fixed to a single bone without a volume and has no written mesh, warp, shape, form, opening or lattice, it is cut as smoothly as in the command-line renderer. Otherwise it is cut with a stencil: the edge is hard and there are about four more draw calls. Give each iris its own bone.
- For `"clip": { "outside": … }` it is the cutting layer that must be fixed to a single bone in this way, again on the same page; the cut layer may bend. Then the layer is drawn on its own mesh with smooth edges and costs no draw call. Otherwise the stencil is used, with the same hard edge and draw calls: it cuts where the alpha of the cutting layer is at least one half.
- `blend`: `add` shares the draw call of the normal layers around it, so it costs nothing. `multiply` and `screen` need a blend state of their own: layers of the same mode that follow each other are one draw call, and the layers after them start another. One shadow in the middle of a figure makes three draw calls out of one, two shadows in a row still three.
- With an opaque background and gamma colour space, Unity gives the same picture as the command line, to 1 step of 255. In linear colour space, Unity applies the same formulas to linear light, so half transparent edges, `add` and `screen` look a little different; this is so for `normal` too. In a transparent render texture, `screen` is as on the command line, but `multiply` and `add` do not change the alpha: where nothing is below, `multiply` draws nothing, and `add` leaves only light, which shows once the texture is drawn over something as premultiplied colour.

### The VTuber module

`unity-vtuber/` lets a figure follow a face and a voice. It is for VTuber apps and stands apart: **a game that only plays rigs does not contain it**, unless it is asked for. The core does not know it.

| | without it, as usual | with it |
|---|---|---|
| Unity | `com.woora.runtime` alone | add `"com.woora.vtuber": "https://github.com/zaffre001/woora.git?path=/unity-vtuber#v0.7.1"` to `Packages/manifest.json` |
| Godot | `woora-godot.zip` of a release, or `godot/build.sh` | `godot/build.sh --vtuber` |
| Browser | `woora-web.zip` of a release, or `web/build.sh` | `web/build.sh --vtuber` |

Which control follows what is written in a separate file, `follow.json` beside `rig.json`. The rig does not mention it, so leave it out of a game. A figure may have more than one: `danmu/gesture.json` is the same face following as `danmu/follow.json` with the shoulders and the hands added, and shows a gesture moving controls and a gesture changing the drawing.

```jsonc
{
  "wooraFollow": 1,
  "mirror": true,                  // optional, the default: moves like a mirror image
  "strength": 1,                   // optional, 0.1 to 5: for every link with full and most
  "mouth": "both",                 // optional: face, voice, or both: the voice while somebody speaks, else the face
  "controls": {                    // controls or channels of the rig
    "turn":   { "from": "yaw", "full": 26, "most": 14 },                // most * tanh(strength * yaw / full): never past 14
    "browR.y": { "from": "browR", "range": [-0.375, 0.625], "to": [3, -5] },    // a share of the way from 3 to -5
    "smileMouth": { "from": "smile", "above": 0.6, "below": 0.45 },     // a switch: 1 above 0.6, 0 again below 0.45
    "view":   { "from": "yaw", "steps": [-60, -25, 25, 60], "slack": 5 },   // bands: -2 to 2 here, counted from the band that holds 0
    "round":  { "from": "yaw", "steps": [25, 60], "slack": 5, "either": true },   // how far, not which way: 0 to 2 whichever side
    "views":  { "from": "yaw", "steps": [25, 60], "slack": 5, "either": true,
                "wear": ["front", "quarter", "side"] },                 // a skin group (2.8), not a control: one option for each band
    "armOut": { "from": "handLX", "above": 0.5, "below": 0.3 },         // a switch that only opens others need not be in the rig
    "outfit": { "from": "gripL", "above": 0.7, "below": 0.4, "hold": 0.3, "toggle": true,
                "wear": ["white", "navy"], "with": ["armOut"] },        // a fist held 0.3 s with the arm out changes the outfit over, and it stays
    "raised": { "from": "-handLY", "above": 0.5, "below": 0.3 },        // turned round: on as the hand goes up, where handLY falls
    "fistL":  { "from": "middleL", "above": 0.7, "below": 0.4 },        // each finger is a signal of its own
    "point":  { "from": "-indexL", "above": -0.3, "below": -0.5, "with": "fistL" },   // the index straight while the middle finger is curled
    "purse":  { "from": "smile", "range": [0.5, 0.85], "to": [1, 0], "with": "smileMouth" },   // 0 while that switch is off, or while what it reads is not there
    "talk":   "talk"                                                    // the signal as it is
  }
}
```

| Signal | Value |
|---|---|
| `yaw` `pitch` `roll` | degrees from how the person sits: to the right of the screen, down, clockwise |
| `x` `y` | centimetres to the right and down |
| `lookX` `lookY` | where the eyes look, about -1 to 1 |
| `brow`, `browL` `browR` | both brows or one: above 0 up, below 0 down |
| `lidL` `lidR` | 0 open to 1 shut. Already a clean movement; use them as they are |
| `smile` `puff` `talk` | 0 to 1: the smile, puffed cheeks, how far the mouth is open |
| `mouthForm` | -1 round as in "oo" to 1 wide as in "ee" |
| `bodyYaw` `bodyRoll` | degrees the shoulders are turned and tilted, from how the person stands. Which way the body is turned is read from the depth of the two shoulders; a tracker that gives no depth is read from their width and the head (see below) |
| `bodyX` `bodyY` | where the shoulders stand, from where they stood: hundredths of the width they stood at while being centred, to the right and down. That width and not the one of the moment, since turning foreshortens the line between the shoulders, which would otherwise carry a body that stood still further the further it turned |
| `handLX` `handLY` | the figure's left hand from its own shoulder, in arm lengths: a stretched arm is 1. To the right of the screen and down |
| `handRX` `handRY` | the same for the right hand |
| `handLRot` `handRRot` | which way the hand points in the picture, in degrees: 0 with the fingers up, 90 pointing to the right of the screen |
| `gripL` `gripR` | 0 an open hand to 1 a fist: the four fingers that curl as one number, with the thumb left out |
| `thumbL` `indexL` `middleL` `ringL` `pinkyL` | each finger of the left hand: 0 straight to 1 curled into the palm. A thumb is read at its two outer joints, so one held up from a fist is near 0 and one folded over the fingers near 1 |
| `thumbR` `indexR` `middleR` `ringR` `pinkyR` | the same for the right hand |

- Left and right are the figure's own, and the mirror is in the signals already.
- How the person sits in the first half second counts as looking straight ahead, and how they stand as square to the camera. `Recenter` sets both again.
- A body is measured in shoulder widths and arm lengths, so sitting nearer or further from the camera changes nothing, and a long arm and a short one both reach 1. An arm pointing at the camera is barely any arm in the picture, so an arm counts as no shorter than the shoulders were wide: a hand held out at the camera stays by its shoulder rather than reading as held all the way out to the side.
- **Five things are followed, each let go of on its own**: the face, the voice, the body, and each hand. A hand that leaves the picture takes its own arm back to the clips after 0.6 s and leaves everything else following; a face lost while the body stays takes back only what the face moves. `Follower.Watching` says whether a body is being followed, and `HandL` and `HandR` whether each of the figure's hands is.
- **Steps** cut a signal into bands and give which band it stands in as a whole number, counted from the band that holds 0: with `[-60, -25, 25, 60]` that is -2 to 2, so one link covers both sides where a switch covers one. The numbers must rise. It takes `slack` past a step to leave a band, so a head that rests on a step does not flutter between two. The value is never eased in: it picks, it does not move. Use it to choose a drawing, as a look or a skin does.
- **Either** reads a signal as its size, with no side to it, so a head turned 40° one way and 40° the other read alike. It fits a figure whose other side is the same drawing mirrored: list one side's steps, `[25, 60]`, and the bands run 0 to 2 whichever way the head goes. Any link may say it, not only steps. Nothing it is given may then go below 0 -- a step, either end of a `range`, an `above` or a `below` -- since the signal never gets there, and such a number is an error rather than a half of the link that quietly does nothing; the side itself is still there to be read, so a switch on `yaw` can turn the mirror on while these bands say how far round the figure is.
- **Wear** puts on a skin option (2.8) instead of moving a control, so the name is a skin group of the rig. It names the option for each value the link can give, lowest first: one for each band of `steps`, or two for a switch, one while it is off and one while it is on. A figure drawn a second and a third time, from halfway round and from the side, then changes over as the head turns, and the `with` of each option (2.8) stops the bones, chains and hair of the views it is not wearing, so a view costs nothing while it is not shown. `none` wears nothing. Only a link that picks may wear one: a figure is in one skin or the other, never half way between two. A face lost for good brings back the first option. It puts an option on only when what it picks changes, so the game may put on another option of that group itself, as from a key for an outfit, and that stays until the link picks again; a link that has not followed anything yet leaves the group as it is. `woora follow` says how long each option was on, so an option at 0 was never reached by that take.
- **Turned round**: a signal written as `"-handLY"` is read turned round. A switch goes on only as its signal rises, so this is how one goes on as a signal falls: a hand raised, where `handLY` is negative. It works in the short form too: `"lookX": "-handLX"`.
- **Hold** is how many seconds a signal must stay past a threshold or a step before a link that picks changes: `"hold": 0.3`. A hand that passes through a fist on its way somewhere does not set it off, and a fist that opens for a moment does not undo it. Only a link that picks may hold.
- **Toggle** makes a switch change over each time it goes on, and keep where it was put: one fist puts the navy outfit on, the next takes it off. It keeps it while its hand is out of the picture, and a hand that comes back already a fist is no second press. Only a switch may toggle.
- **With** names a switch, or a list of them, that must all be on for the link to listen: `"with": ["armL", "armR"]` for a gesture of both hands. While one is off, or while what it reads is not there, the link gives 0, and a toggle counts no press but keeps where it was; a press counts only when made with the gates open, not when an arm goes out with the hand already shut. A switch that only opens others need not name anything in the rig. A link may wait on a switch that waits on another, but not round in a ring.
- **Fingers** tell gestures apart that one `grip` cannot: a fist, a finger pointing, a V, a thumb up. Each is a switch or two away, with `with` for the fingers that must be down and a signal turned round for the ones that must be straight, as `point` above. A finger goes with its hand: it is let go of when the hand leaves the picture.
- **Picked**: each time a link that picks lands on another value, the host is told its name and the whole number it gives now, once the figure is set: a switch 1 and then 0, a toggle where it was put, steps their band. So a gesture can do something outside the figure, as play a sound or change the scene. A switch that only opens others is told too, and a link that stops listening, as when its hand leaves, goes back to 0 and says so. In the core it is the event `Follower.Picked`; `woora follow` lists them under `picks`, with the second each came at. A link that picks may name nothing in the rig: it then moves nothing and is only told, and `check` says so as a warning, since a misspelled name looks the same.
- **A body turned, without depth.** MediaPipe and VMC give depth, but a tracker of your own may not, and leaves the shoulders' `Z` at 0. How far the body is turned is then read from how much narrower the shoulders are than the width they stood at, as a line seen from the side is shorter: half as wide is 60°. Which way is the side the head is turned to, at least 5° of `yaw`, and it is kept while the body stays turned, also while the face is lost. Sitting further back narrows the shoulders too, so up to 5% narrower is still square: a turn under 18° reads 0, 30° reads 24°, 40° 36° and 60° 58°. A body turned while the head stays to the camera is not seen to turn.
- **Clips play on.** A followed control takes the place of what the clips do with it, with the channels it drives and with other controls that drive these, such as the `blink` of an idle clip. Hair, breath and arms go on. Without a face for 0.6 s everything goes back to the clips. In the core this is `skel.Cover(name, share)`.
- **A face turned away** is lost by every tracker, and the figure is not to snap back to the front. So a face that goes missing while turned further than 35° is held for 3 s instead of 0.6 s, and the figure stands where it was until it comes back. `Follower.Away` says whether the last face was that far round.
- **Where a body comes from.** A tracker sends it beside the face, and the two come and go on their own. VMC carries it in the same `/VMC/Ext/Bone/Pos` messages as the head: woora puts the chain from `Hips` out to each `Hand` together, so the arms follow from the bones the app already sends, and reads `gripL` and `gripR` from the four fingers that curl, where a right angle is a fist. Each finger is the bend of its `Intermediate` bone, where a right angle is curled, and a thumb the bend of its `ThumbIntermediate` and `ThumbDistal` together, where 120° is. A bone an app leaves out is taken as still, so a model without `UpperChest` still has arms, and a finger it does not send is straight. In the browser, `readBody` takes what MediaPipe's PoseLandmarker and HandLandmarker found; the pose alone gives the arms, and the hands add the fingers. Hands without a pose say nothing, since an arm is read from its shoulder. Each finger is the bend of its joints in the hand's world landmarks, which are in metres, so it reads the same whichever way the hand is turned, and 240° of a finger's three joints or 120° of a thumb's two is curled. `gripL` and `gripR` stay how near the tips are to the knuckles in the picture, as they were, so they may not be the four fingers' average there.
- A voice alone moves `talk` and `mouthForm`.
- **Calibrated to one voice**, the lip sync tells the vowels *ah, ee, oo, eh* and *oh* apart (`a i u e o`). Let the person hold each of them for about a second: `Learn` before each, `Learned` says when it is enough, `Finish` gives a `Voice`. Its text is a small file (`"wooraVoice": 1`) of numbers about the vowels, with no sound in it; keep it and give it back as `LipSync.Voice`. It holds for that person and microphone. `Voice.Told` says which vowels sounded alike. Without calibration, the lip sync only tells round from wide, as a guess.
- A **take** is what a tracker saw, as numbers: `{ "wooraTake": 1, "names": ["yaw", "jawOpen", …], "frames": [[0, 1.5, 0.2], [0.033], …] }`. A frame begins with its time; one with nothing else has nobody in it. Names are `yaw pitch roll x y`, the 52 shapes of ARKit, `voice` and `voiceForm`, a body's `shoulderL shoulderR elbowL elbowR wristL wristR` each with `X`, `Y` and `Z`, then `wristLRot wristRRot gripL gripR handLSeen handRSeen`, the fingers `thumbL indexL middleL ringL pinkyL thumbR indexR middleR ringR pinkyR`, and last `faceSeen` and `bodySeen`, which say which of the two the tracker had in that frame. Without those two a full frame means the face was seen where the take names any of a face's numbers, and the body where it names any of a body's. `woora follow rig.json --take t.json` plays it on the figure, so it can be checked without a camera.
- A body's spots are where a joint stands in the camera's picture: `X` and `Y` a share of its width, 0 at the left and at the top, and `Z` the same measure toward the camera.

**Unity**: add `SkelFollower` to the prefab and give it `follow.json`. With the source `Vmc` it receives data from a tracking app that sends the VMC protocol to port 39539 of this computer. For another tracker, fill a `Face` and call `See(face, seconds)`, or a `Face` and a `Body` and call `See(face, body, seconds)`; either may be null in a frame where the tracker lost it. `otherWay` and `strength` are on top of what the file says. A link that picks calls `onPick` with its name and value, which can be wired in the Inspector, and the C# event `Picked`. `SkelVoice` beside it moves the mouth with the microphone; give it other sound with `Hear`. To calibrate it, call `Learn(0)` to `Learn(4)`, then `FinishLearning`; a kept voice goes into its field `voice` or to `UseVoice(text)`. With this module in the project, write a Microphone Usage Description in the Player Settings, also if nothing uses `SkelVoice`: without one Unity does not build for macOS.

**Godot**:

```gdscript
$Hero.follow("res://hero/follow.json")              # receives VMC on port 39539; a second argument sets another port, 0 none. Returns false on failure
$Hero.see({ "yaw": 12.0, "shoulderLX": 0.6 }, delta) # a tracker of your own: a face and a body by their own names, in the one dictionary; {} when nobody is there
$Hero.picked.connect(func(name, value): if name == "outfit": $Ding.play())   # a link that picks landed on another value
$Hero.hear(capture.get_buffer(n), AudioServer.get_mix_rate())   # lip sync, from an AudioEffectCapture
$Hero.learn_vowel("a")                               # then i, u, e, o, each until learned() is 1, while hear gets the sound
var mine = $Hero.finish_voice()                     # the voice as text, for use_voice(mine) the next time
$Hero.recenter(); $Hero.unfollow()                  # also following(), follow_mirror(on), follow_strength(value)
```

**Browser**: `import { Follower, read } from './vtuber.js'`; `web/demo/face.html` shows it with MediaPipe. The `Follower` there has `learn`, `learned`, `finishVoice` and `useVoice`, and `step` calls `onpick(name, value)` for a link that picks. With `?stream` the page has no panel and a transparent background. With `?model=mine.woora` it opens a model that this server has, instead of the demo character and instead of what this browser kept, so a phone or another device on the network needs no file of its own; an address on another server is refused.

**Streaming with OBS** (28 or newer) needs no server and no plugin. The page with the camera stays in a normal browser, and OBS shows `web/demo/obs.html`, the figure alone on a transparent page. Between the two, `obs.js` uses the WebSocket server inside OBS on the same computer:

1. In OBS, *Tools > WebSocket Server Settings*: switch the server on and copy the password.
2. In `face.html`, open your own model: a file from `woora pack hero/rig.json -o hero.woora`. [Make a streaming model from your art](docs/vtuber-model.md) explains how to make one. Without it, the demo character is shown. Its clips, faces and outfits become buttons, and the part that is seen can be moved and zoomed.
3. Under *Show in OBS*: connect with that password, then press *Add to the current scene*. Chrome asks once whether the page may reach this computer.
4. Leave the page open while you stream. It goes on when other windows cover it, and connects again by itself when OBS was closed.

```js
import { Obs, Sender, receive } from './obs.js'
const obs = await Obs.connect({ password, port: 4455, onclose })   // throws an Error with `why`: 'password', 'blocked' or 'absent'
const source = await obs.place({ name: 'hero', url, shape: 1.3 })  // a browser source in the scene that is live
const sender = new Sender({ gesture: '' }); sender.obs = obs       // the page with the camera
await sender.give(source, await readModel(text))                   // a .woora file, with readModel from './model.js'. True once it is drawn in OBS
sender.send(values, dt, voice); sender.set({ gesture: 'wave' }); sender.recenter()   // recenter together with the follower
follower.onpick = (name, value) => sender.pick(name, value)        // a gesture, told to OBS and to what listens to it
const link = receive({ follower, onstate, onmodel })               // the page in OBS: web/demo/obs.html is the example. link.shows(id) says which model is drawn
```

**A gesture in OBS.** While it is connected, `face.html` tells OBS of each link that picks, in two ways. Every program connected to the WebSocket server of OBS gets a `CustomEvent` of `{ "woora": "pick", "name": "outfit", "value": 1 }`. And the Advanced Scene Switcher plugin, where it is installed, gets the message `woora outfit 1`: a macro with the condition *Websocket* waiting for that message can change the scene, show a source or play a sound. Without the plugin the message goes nowhere, and nothing else changes.

`load(canvas, { model })` in `woora.js` draws such a file too. Of the person only numbers are sent, never a picture or a sound, but every browser source of that OBS gets them. A model is sent encrypted, with a key in the address of its own source, so that other sources cannot read it; who can open OBS on that computer can. It stays on the computer: in the browser and in OBS. While a model is being sent, for about a second, small dots in the upper left corner of the source tell which one is drawn. The password gives full control of OBS: `face.html` keeps it in the browser only if asked to. OBS loads no page whose certificate nobody has signed, so to try your own build on one computer, use `python3 web/serve.py --only-here`, which serves `http://localhost:8080`.

## 5. Commands

| Command | What it does |
|---|---|
| `woora import picture.psd -o folder` | writes the layers as PNG and a starter rig, and names what it could not take over (below) |
| `woora convert hero.json -o folder` | turns Spine exports into rigs, a file or everything in a folder at once. Each figure gets a folder of its own (below) |
| `woora review rig.json` | `check`, `range`, `sheet`, `trace` and `shake` in one go: one report and one picture |
| `woora diff before.json after.json` | shows what looks or moves differently after an edit, and what does not |
| `woora match rig.json original.png` | shows where the figure at rest differs from the picture it was made from (below) |
| `woora check rig.json` | reports format errors and rigging problems as JSON |
| `woora info rig.json` | summarises names, channels and ranges |
| `woora get rig.json blink "hair front"` | shows parts of the rig as they are written, what they use and what uses them. Without a name, the names of everything (below) |
| `woora set rig.json clips.idle.length 8` | changes, adds, takes out or moves parts, and writes the file only if that makes no new errors (below) |
| `woora view rig.json --set head.turn=12 --show bones,grid` | draws one pose |
| `woora range rig.json` | draws each control, and each shape that no control moves, at minimum, middle and maximum in one picture |
| `woora forms rig.json` | draws every look of each form, opening and lattice on its grid, and tells which ones are written, mirrored or a sum, and how far the chains swing that a form reads |
| `woora sheet rig.json --clip idle --frames 12` | lays a clip out in one picture |
| `woora trace rig.json --clip idle` | gives the range, speed and loop seam of bone tips as numbers and a picture of their paths |
| `woora shake rig.json` | moves the whole figure and gives the response of the hair as numbers and a picture |
| `woora video rig.json --clip idle -o idle.mp4` | makes a video (`.mp4`, `.webm` with transparency, `.gif`) or, for `-o folder/`, a set of transparent PNGs. `--show` draws the same overlays as in `view` |
| `woora looks rig.json` | draws every outfit and every expression of each group in one picture |
| `woora follow rig.json --take t.json` | plays what a face tracker saw on the figure, as a picture or a video (see The VTuber module). `--map` names the follow file, else `follow.json` beside the rig; `--clip` plays a clip with it. It says how far each control went, how long each skin was worn, and under `picks` when each link that picks landed on another value. `woora check rig.json --map follow.json` checks the file against the rig |
| `woora ask rig.json` | opens a page on this computer where a person plays the figure, marks a place and writes what should change (below) |
| `woora notes rig.json` | lists the notes still open; `--done 2 --say "what changed"` answers one (below) |
| `woora atlas rig.json` | packs the layers into an atlas. `woora atlas outfit.json` does so for an outfit file (2.19) |
| `woora pack rig.json -o hero.woora` | the whole figure in one file: rig, atlas, pages and the `follow.json` beside it (or `--map`). `--crop` is the part a page shows at first. For the streaming page in section 4 |

`get` and `set` read and change one part at a time, so that nobody has to read or rewrite the whole file. `get` prints text, not JSON, since quotes inside JSON would make it longer.

```
$ woora get danmu/rig.json blink
controls.blink  (line 153)
"blink":  { "range": [0, 1], "drive": { "lidR": 1, "lidL": 1, "browR.y": 4, "browL.y": 4 } }
uses: warps lidR, lidL; helpers browR, browL
used by: forms cheeks; clips idle, shrug, gaze, sway
```

- **Paths** are those of error messages: `bones.head.at`, `clips.idle.tracks.head.rot`, `layers[3].bind`. A layer also goes by its name, `layers.hair front.bind`, which stays right when the order changes. A name alone is enough: `get` shows everything that has it, such as a chain and a layer, and `set` asks which one is meant. A link such as `lockR_2` stands for its chain.
- `get` shows a part with the comment lines right above it and the comment behind it. `uses` and `used by` go one step and give names only; a path inside a part, such as `clips.idle.tracks`, is shown without them.
- `set` takes pairs of a path and a value in JSON, or the word `remove`. Only that text changes: comments, spaces and the rest of the file stay. `[n]` one past the end adds to a list, and a section that is missing is made.
- **The changed rig is read before it is written.** If it has an error that was not there before, the file stays as it is, the exit code is 1, and `issues` and `stillUsed` tell why. So put changes that need each other, such as a new bone and the layer bound to it, into one call. Errors that were there before do not stop a change; `errorsBefore` counts them. `set` finds errors of the format only: look at the result with `review`.
- A new layer goes in front of all others, and gets its name from the path. `--front face` or `--behind face` puts the layers of the call right in front of or behind that one, in the order written. To move a layer, give it without a value: `woora set rig.json nose --front "hair front"`.
- `commentsGone` lists comments that went with what was replaced or taken out. If one was meant for more than that part, put it back.
- Longer changes come from a file, `--edits changes.json`, or the standard input, `--edits -`, which also keeps quotes safe from the shell. Comment lines above a path go above its part, in place of those that are there:

```
woora set hero/rig.json --edits - --front "hair front" <<'END'
{
  // turns by itself, see the clip twinkle
  "bones.pin": { "parent": "head", "at": [510, 210] },
  "layers.star": { "at": [480, 180], "bind": "pin" },
  "remove": ["clips.old"]
}
END
```

`get` also reads an outfit file (2.19), and then names only what is in that file. `set` does not change one, since only its rig can tell whether it is right.

`ask` and `notes` let a person direct and somebody else, usually an AI agent, edit. **The page never changes the rig.** It plays clips, changes clothes and faces and tries controls, all only to look at. Drag the mouse to draw on the picture, describe the change, and the note is kept in `notes/` beside the rig: a line in `notes.jsonl` and a picture with the marks.

- `notes` gives for each open note its `text`, the marked `image`, the pose (`clip`, `t`, `wear`, `face`, `set`), and `see`, the command that draws this pose again. Each of its `marks` has a `box` in canvas pixels, the `layers` seen there, those that fill most of it first, and the `bones` and chains that move that place. A line that comes back to its start means what it goes round, any other what it crosses.
- The page reads the rig again as soon as it, one of its pictures or an outfit file of `--with` is saved. While the rig has errors it says so and keeps showing the last good one. An answer from `--done` appears under its note.
- The page is in Korean or Japanese where the browser is, and in English everywhere else. `?lang=en`, `?lang=ko` or `?lang=ja` after its address chooses one.
- Only this computer can open the page. `--port` (8765) is for a second figure at the same time, `--open 0` opens no browser, and Ctrl-C stops it. Clips play at 15 pictures a second, the first 60 seconds of them.

What `import` does with a PSD (8-bit RGB):

| In the PSD | In the rig |
|---|---|
| layer mask, opacity and fill, also those of folders | worked into the alpha of the PNG; the report says `maskInPicture` and `opacityInPicture` |
| clipping to a layer | `clip` |
| hidden layer, or a layer in a hidden folder | `"hidden": true` |
| multiply, linear dodge (add), screen | `blend` |
| other blend modes, and modes of folders | drawn as normal, listed under `blendModesLost` |
| effects (shadow, stroke…), adjustment layers, feathered mask edges, blend-if, clipping to or of a folder, vector masks that are not in the pixels | not taken over, listed under `lost` |
| layers without pixels | left out, listed under `emptyLayersSkipped` |

The opacity of a folder is given to each layer in it, so where its layers overlap, more shows through than in the painting program.

If `rig.json` is there already, `import` writes the PNGs again and changes nothing in the rig but `at`: `clip`, `blend` and `hidden` are then in the report alone. Each PNG keeps its place on the canvas (in its `oFFs` and `caNv` chunks), so a layer moves as far as its picture did, and one that you had moved by hand keeps its distance. The report has:

| Key | What |
|---|---|
| `moved` | layers whose `at` was changed, old and new |
| `movedByLikeness` | the same for PNGs of woora 0.7.0 or older, which do not know their place: the old and the new picture agree there. Look at them |
| `notMoved` | layers whose picture changed and whose place is not certain: a cropped PNG of another size, a sheet (`grid`, `cell`, `uv`), a mesh without `at`. Set them yourself |
| `notInRig`, `notInPicture` | layers that only the picture, or only the rig, has. `import` neither adds nor removes any |
| `canvasDiffers` | the PSD has another canvas than at the last import, so no layer was moved. Give it the old one and import again, or import it into a new folder |

A folder of PNGs knows the place of a layer if the PNG is as large as the canvas or was written by `import`. Points of a rig that lie on a changed picture, such as `bones` and `zones`, stay: look at it with `view`.

`convert` reads Spine JSON of 3.8 to 4.3 and `.skel` of 4.0 to 4.2, with the `.atlas` and its pictures beside it, or loose PNGs. It has been tried on real files of 4.2 only. One unit becomes one pixel, and the result is an ordinary rig that knows nothing of Spine. `lost` lists what could not be taken over, and `compared` gives how far the vertices are from the source, at most and on average, in pixels.

- Bones, slot pictures, meshes, skins, clips, events, points and bounding boxes become their counterparts. A second bone named `... slant` appears where a bone is stretched along a slant, and shapes named `... mend` keep meshes in place.
- IK, transform and path constraints are written into the clips as keys. The clips look the same, but a limb no longer reaches for its target in a game: add `ik` for that. Physics, sliders and picture sequences are left out.
- Skins in folders (`hair/red`) become one group for each folder, others the group `skin`. Where two groups have the same part, the one with fewer parts wins. A full outfit that is worn by default is taken off with `none`.
- A clip is marked `loop` when its last pose meets its first. Change it in the rig if it should play once.

Every command that draws accepts `--wear outfit=casual,hat=none` and `--face smile`, or for each group `--face eyes=wink,mouth=smile`. `--show ik` marks limbs and targets, `--show paths` the curves, their points and the bones on them, `--show helpers` the helper joints and the bones they follow, `--show areas` the areas and points, `--show vertices` the mesh vertices, and `--show forms` the points of the forms. What is off in the current outfit is not drawn. `--wear` puts things on in the order written, and `--tuck top=in` or `top=over` sets where a top is (2.8.1). `view`, `sheet` and `video` cut with `--cut "layer,layer:x,y,x,y"`, more strokes after a semicolon, and `--after 0.3` lets the pieces fall for so long (2.20). They pull with `--grab "layer:x,y,x,y"`, from the first place to the last, and draw it held. `--drop back` lets go and `--drop keep` leaves it bent; `--after` says how long ago (2.21). `--weld "layer:onto"` or `--weld "layer:onto:fade"` welds first, in the pose that is drawn (2.22).

`--with gown.json,hat.json` adds outfit files (2.19) to the rig, in this order, for every command that reads a rig. `check rig.json --with gown.json` finds the problems of the outfit together with its rig, and names those of the outfit `gown: ...`. `diff` adds them to both rigs.

Commands that use a clip accept `--over wave,nod:add` for clips on lanes 1, 2 and so on. `view --hit 320,160` names the area at that place. `trace` and `info` give the times of events; `info` also gives the times of `order` keys and the `with` of each option, and for rigs that use them the cells of sheets and the faces.

`review` is the quickest way to look at a whole rig. Its picture shows the rest pose, every control at both ends, each shape that no control moves, the corners of forms with two or three controls, every expression, the outermost looks of a swing, the peak of each shake and eight moments of every clip. The report has the issues of `check`, the points that move most in each clip, and for each chain the shake that moves it most. It looks at one outfit: choose it with `--wear`. `notWorn` names chains that move only in other clothes. Narrow it with `--clip idle,wave`. Use the single commands to look closer.

`diff` compares two rigs with the same canvas at rest, with every control at both ends, in every outfit, with every expression, and at 24 moments of every clip. Controls, clips and shakes are also tried in the clothes that have a `with`. The same rig always moves the same way, so every difference comes from the edit.

- `changed`: poses and clips that differ, with the worst moment, the share of pixels, the box around them, and the layers that moved and how far (px). `unchanged` lists the rest
- `swings`: chains that answer a shake differently, as [before, after]
- `events`, `areasAndPoints`: events, areas and attachment points that differ. The pictures do not show them, so a pose can be under `unchanged` all the same
- `forms`: forms that now follow something else or have another `spring`, as [before, after]
- `added`, `removed`, `newPictures`, `clipLengths`: what is in only one of the rigs, layers with another picture, and clips that have another length or loop differently
- `notComparable`: layers whose mesh changed, so only their pixels are compared
- `faceSettings`: groups of faces whose `default`, `fade` or `blink` changed. Left out when there are none
- A layer counts as moved from 0.05 px, and a pixel as different from 3 steps of 255. Things that happen only between the 24 moments can be missed

Pictures missing next to one rig are taken from the other, so the version before an edit can be a lone file: `git show HEAD:hero/rig.json > before.json`, then `woora diff before.json hero/rig.json`.

`match` draws the figure at rest, or with `--set` and `--wear`, at the size of the canvas and compares it with the picture it was made from, an 8-bit PNG. Use it after a person or a model has split an illustration into layers. A picture of another size is scaled (`fitted`), but it must show the same part as the canvas. The report starts with `ok` and `why`. `ok` is true only when no place differs and `missing` and `extra` were measured and are under 0.1 percent; `why` lists what keeps it false. Read them first: `like`, the percent of pixels within 12 steps of 255 of the original, counts only pixels drawn in both pictures, so a part that is not there at all leaves it at 100. Then come `missing` and `extra` (below), `background` and the `places` that differ, largest first, each with its box, its share of the picture and the layers in front there:

- `blurred`: less than 0.6 times the detail of the original. `busy`: more than 1.7 times, such as lines that are not in the original
- `darker`, `lighter`, `other colour`: more than 10 steps off on average
- `different`: pixels that differ while colour and detail agree on the whole, such as a part that is in another place
- `missing`, `extra`: holes, and parts beyond the original. As places, and as percent of the original in `missing` and `extra`. With a transparent original (`background` is `transparent`), every pixel counts. An opaque original whose edges are mostly of the colour of a corner has that colour as its `background`, and then only pixels of another colour count: a white part on a white background is not seen to be missing. When the edges are not of one colour, `background` is `unknown`, `missing` and `extra` are null and `ok` is false: only what lies inside the figure is compared, and a lost part does not show. Give the original with a transparent background

The picture shows the original, the figure and the places in colour, then the four largest close up. Places are found in squares of a 64th of the canvas, so a fault much smaller than that can be missed. What the original hides, such as the hair behind a face, cannot be compared. The exit code is 0 whenever the pictures could be compared, whatever `ok` is.

`shake` tries three things from a resting pose. `step` is a quick step sideways, `hop` a jump and landing, and `tilt` a lean of 15 degrees about the feet and back. With `--clip` it does them during the clip. In the picture the camera follows the figure but does not tilt. For each chain and each helper with a `spring` it gives:

- `lag`, `peakAt`: the farthest the tip gets (px) from where it would be without physics, and when. With a clip or wind, the distance they cause is included
- `stretch`: the most any link shortened and lengthened (%)
- `swings`: how many times it passed its place after the movement ended
- `settle`: seconds from the end of the movement until it rests. null if it does not rest within 10 seconds
- `folds`: layers that folded or tore during the movement, and the worst moment

Try a different gravity with `view --set gravity=-1`. `range --only gravity,lockR.wind` draws global and chain channels too.

Rigging problems that `check` finds: loops that do not close, layers that fold or tear at either end of a control or during a clip (layers with a warp are left out, since they fold on purpose), chains with no layer bound to them, helpers that nothing uses, layer pictures cut off at an edge, limbs that cannot reach their target during a clip, layers that can never be seen, and layers shown without the layer that cuts them. For the newer features it also finds:

- `order`: a key with the same order as the one before it, one that is always the original order, and a layer behind the one that cuts it
- `areas`: areas off the canvas and outlines that cross themselves
- `shapes`: those that fold at 1, that move nothing, that push farther than their points, and points closer together than the mesh
- `forms`: looks that fold (also those that are a sum), keys that their control never reaches, keys for a swing that no clip and no shake gets half way to, layers that the form never moves, and points closer together than the mesh
- `faces`: expressions that fold, that change nothing or that show a layer which stays invisible, a `blink` that is never used, and keys of a clip that change nothing. Layers that can never be seen are looked for in clothes and faces together
- `paths`: bones far from their curve or past its end in the picture, bones that run off the end during a clip, bends that are too sharp for the length of the bones, paths whose bones move nothing
- `with`: outfits in which a layer shows while the bone that moves it is off. Clips and controls are also tried in the clothes that have a `with`

The examples are `examples/claude` (one clip for each big feature, on one picture), `danmu` (physics, outfits, and helpers for brows, shoulders, collar and sleeves), `examples/walker` (walking with IK), `examples/bear` (helpers), `examples/snake` (bones on a path) and `examples/robot` (lanes, events, drawing order, areas and points, outfits with bones, arms that lengthen, and shapes).

All results are JSON, except those of `get`. On failure the exit code is not 0. `woora test` verifies the core with small rigs whose answers are known. Building needs the .NET SDK, 8 or newer, on Linux, macOS or Windows (`woora.cmd` in cmd and PowerShell). On a Mac without the SDK, the compiler that comes with Unity is used; setting `WOORA_UNITY` picks it even when there is an SDK. With neither, `woora` and `woora.cmd` run `.build/bin/woora` (`woora.exe`) if it is there: the prebuilt binary for your system from a release, which needs nothing else.

## 6. Not in v1

A visual editor, playing or writing files of Spine and Live2D (`convert` only reads Spine once), IK with three or more bones, and hair collision. When they are needed, the format version goes up.
