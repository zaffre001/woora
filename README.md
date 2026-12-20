# woora: 2D skeletal animation for AI agents and Unity

Rig and animate a layered 2D character (PSD or PNG) with Claude Code, Codex or any agent that has a shell. Open source, MIT.

<img src="docs/danmu.gif" width="300" alt="danmu breathing, looking around and blinking while the hair sways"> <img src="docs/danmu-bones.png" width="400" alt="The same figure with its bones and hair chains drawn on top">

The agent writes one text file, runs commands and checks the result in images and numbers.
There is no editor for people. The same C# core draws on the command line and plays in Unity and Godot.

**[Try it in the browser](https://zaffre001.github.io/woora/demo/)**, or let the figure [follow your face](https://zaffre001.github.io/woora/demo/face.html) with the webcam. The video stays in the page.

**[Play Christmas jelly](https://zaffre001.github.io/woora/demo/jelly/)**: drop emoji and join two alike, up to the tree. The page rigs all ten by itself, and a whole game fits in a link.

*Woora is from 裏 (ura), the lining hidden inside a garment that gives it its shape.*

## What it does

- **One text file.** Bones, physics, outfits and clips live in `rig.json`, in pixels of the original picture. No vertices or weights to write: they come from the picture's alpha and the bones.
- **Hair and cloth.** Draw a line from root to tip and it becomes a spring chain that lags, stretches and feels wind and gravity. Put several together and they move as one mass, described in words: `"long heavy silky"`.
- **Head turns from one picture.** A head is treated as a rounded volume, so it turns without drawings for each angle. For a face up close, key forms as in Live2D set the outline and the features for each angle.
- **Joints that fix themselves.** Helper joints keep elbows from thinning, swell muscles and let soft parts wobble.
- **IK, eyelid warps, shapes, outfits and texture atlases.** Limbs can lengthen to reach, and outfits can bring their own bones and cloth.
- **Clothes that know the order they are put on in.** Trousers put on after a shirt take it in, and a shirt put on after them hangs over. Nothing to draw for the pairs. [Try it](https://zaffre001.github.io/woora/demo/closet/).
- **Layers that can be cut while they move.** A stroke cuts the mesh, the edge gets its outline, the lock falls down, and the rest swings on. Cuts can be undone. [Try it](https://zaffre001.github.io/woora/demo/cut/).
- **Layers that can be taken by the hand.** A lock of hair bends under a finger, swings back when it is let go, or stays as it was left. [Try it](https://zaffre001.github.io/woora/demo/bend/).
- **Layers that can be welded.** A ribbon stays on the hair it was put on, however it swings, and a lock that was cut off can be picked up and put on again. [Try it](https://zaffre001.github.io/woora/demo/cut/).
- **Figures that feel alive.** A small script sets the controls: she looks about, breathes, blinks and smiles without a loop, and answers when her head is stroked, her cheek poked or her hair pulled. Hair and clothes follow by themselves. [Try it](https://zaffre001.github.io/woora/demo/alive/).
- **Mouths that open and shut as drawn.** The lips bend between two lines and keep their thickness, and the tongue is uncovered, not squashed.
- **Grids in grids, and keys for colours.** Lattices bend an area and can sit in one another. Keys move, turn, scale, slant and tint any layer, with the easings of tween libraries.
- **Paths, holes and clothes from another file.** Bones follow a curve, a layer can be cut away where another one is, and a game can load a new outfit from a file of its own while the figure plays.
- **Plays in the browser.** The same core as WebAssembly, about 1 MB to download, drawn with WebGL 2. The demo follows your face with the webcam.
- **Ready for a game.** Play clips on top of each other, hear events, change the drawing order, ask what was hit and attach things to a hand.
- **Deterministic.** Physics runs at a fixed 120 Hz; the same input gives the same output.
- **Made for an agent's loop.** `review` checks, draws and measures a whole rig in one call, in about half a second for the figure above on an 18-core Mac. `diff` tells exactly what an edit changed, and `match` where the figure is not like the picture it was made from.
- **Errors meant to be acted on.** Each names its place in the file, the reason and similar names.

<img src="docs/bear.gif" width="280" alt="A bear folding its arms; the elbows stay thick"> <img src="docs/walker.gif" width="200" alt="A figure walking on the spot, its legs driven by IK">

## In a game

<img src="docs/machina.gif" alt="Five cards from Machina breathing, blinking and swaying their hair">

Machina, a card game made in Unity, moves all forty of its character cards with woora. Each card is a finished illustration: [See-through](https://github.com/jtydhr88/ComfyUI-See-through) split it into parts in ComfyUI, the [nodes in `comfyui/`](comfyui/README.md) wrote its rig and idle loop, and the game plays it with the Unity package.

<img src="docs/machina-bones.gif" width="486" alt="The first card, and the same card with its bones and hair chains drawn on top">

## One clip for each feature

All but one of these come from one generated figure and one file, [examples/claude/rig.json](examples/claude/rig.json). Only the lengthening arm is the robot's. The last line of each cell is the clip to look up there.

<table>
<tr>
<td align="center" valign="top" width="33%"><img src="docs/features/physics.gif" width="240" alt="Hair and cloth"><br><b>Hair and cloth</b><br><code>chains</code>: a line from root to tip<br><code>hop</code></td>
<td align="center" valign="top" width="33%"><img src="docs/features/wind.gif" width="240" alt="Wind"><br><b>Wind</b><br>the <code>wind</code> track<br><code>breeze</code></td>
<td align="center" valign="top" width="33%"><img src="docs/features/gravity.gif" width="240" alt="Gravity"><br><b>Gravity</b><br>the <code>gravity</code> track, 0 to -1<br><code>float</code></td>
</tr>
<tr>
<td align="center" valign="top" width="33%"><img src="docs/features/turn.gif" width="240" alt="Head turn with key forms"><br><b>Head turn from one picture</b><br><code>forms</code>: a look for each angle<br><code>look</code></td>
<td align="center" valign="top" width="33%"><img src="docs/features/face.gif" width="240" alt="Blinking and smiling"><br><b>Blinking and smiling</b><br><code>warps</code> for the lids, another drawing of the mouth swapped in while the eyes are shut<br><code>smile</code></td>
<td align="center" valign="top" width="33%"><img src="docs/features/arm.gif" width="240" alt="Raised arm"><br><b>Raised arm</b><br>another drawing of the arm, a <code>hidden</code> layer that takes over<br><code>wave</code></td>
</tr>
<tr>
<td align="center" valign="top" width="33%"><img src="docs/features/feet.gif" width="240" alt="Feet that stay put"><br><b>Feet that stay put</b><br>an <code>aim</code> helper with <code>stretch</code>, from hip to ankle<br><code>sway</code></td>
<td align="center" valign="top" width="33%"><img src="docs/features/stretch.gif" width="240" alt="Arm that lengthens"><br><b>Arm that lengthens</b><br><code>stretch</code> on the <code>ik</code><br><code>pick</code> in <a href="examples/robot/rig.json">examples/robot</a></td>
<td align="center" valign="top" width="33%"><img src="docs/features/order.gif" width="240" alt="Hand behind the hair, then in front"><br><b>Hand behind the hair, then in front</b><br><code>order</code> in the clip<br><code>shy</code></td>
</tr>
<tr>
<td align="center" valign="top" width="33%"><img src="docs/features/lanes.gif" width="240" alt="Waving while walking"><br><b>Waving while walking</b><br>nothing: <code>--over wave</code>, or <code>Play("wave", lane: 1)</code><br><code>walk</code> + <code>wave</code></td>
<td align="center" valign="top" width="33%"><img src="docs/features/outfits.gif" width="240" alt="Outfits"><br><b>Outfits</b><br><code>skins</code>; <code>with</code> switches off the scarf's physics too<br><code>hop</code></td>
<td align="center" valign="top" width="33%"><img src="docs/features/areas.gif" width="240" alt="Hit areas and attachment points"><br><b>Hit areas and attachment points</b><br><code>areas</code>, <code>points</code>; seen with <code>--show areas</code><br><code>sway</code></td>
</tr>
<tr>
<td align="center" valign="top" width="33%"><img src="docs/features/mouth.gif" width="240" alt="Speaking"><br><b>A mouth that opens</b><br><code>openings</code>: two lines, what is between them and the tongue inside<br><code>speak</code></td>
<td align="center" valign="top" width="33%"><img src="docs/features/color.gif" width="240" alt="The star turns and lights up"><br><b>Keys for turn, size and colour</b><br><code>star.spin</code>, <code>star.scaleX</code>, <code>star.glow</code><br><code>twinkle</code></td>
<td align="center" valign="top" width="33%"><img src="docs/features/hair.gif" width="240" alt="Hair and skirt move as masses"><br><b>Hair as one mass</b><br><code>hair</code>: chains, <code>"long light silky"</code>, and the face to keep off<br><code>swish</code></td>
</tr>
</table>

```bash
./woora video examples/claude/rig.json --clip walk --loops 3 --over wave -o walk.gif
```

[docs/features/make.sh](docs/features/make.sh) makes all fifteen. The figure is a fan's personification of Claude, not made or endorsed by Anthropic.

## Requirements

- Linux, macOS or Windows with the [.NET SDK](https://dotnet.microsoft.com/download), 8 or newer. `woora` builds itself the first time and downloads nothing. On a Mac without the SDK it uses the compiler inside Unity instead.
- Or, without either, the `woora` built for your system that comes with each [release](https://github.com/zaffre001/woora/releases) (Linux x64, Windows x64, macOS on Apple silicon or Intel). Run it as it is, or put it in `.build/bin` of the clone for `./woora` to use.
- `ffmpeg`, only for writing videos.
- Unity, only to play rigs in a game. Tested with Unity 6000.2; the package asks for 2021.3 or newer, but older versions have not been tested.

## Use it with an agent

In Claude Code, install the plugin. It brings the tool and a skill that teaches the agent to rig:

```
/plugin install woora --marketplace zaffre001/woora
```

With any other agent, clone this repository and point the agent at [AGENTS.md](AGENTS.md). Then ask for what you want:

> Rig `hero.psd` with woora. Give it an idle clip with breathing, blinking and swaying hair, and show me a video.

To show the agent what should change, say "open woora ask". On the page that opens, pause the figure, draw on it and describe the change. Then tell the agent that you have saved your notes. It edits the rig, and the page updates by itself.

## Try it

```bash
git clone https://github.com/zaffre001/woora && cd woora
./woora review examples/bear/rig.json -o review.png    # every control, clip and shake in one report and one picture
./woora diff before.json after.json -o diff.png        # what an edit changed, and what it left alone
./woora match hero/rig.json hero.png -o match.png      # where the figure is not like the picture it was made from
./woora ask hero/rig.json                              # mark places on the figure and say what should change; an agent reads that with woora notes
./woora view danmu/rig.json --set head.turn=12 --show bones -o view.png
```

In cmd and PowerShell, write `.\woora.cmd` instead of `./woora`. PowerShell splits values at commas, so quote them: `--show "bones,grid"`.

Start from your own art with `./woora import picture.psd -o folder`, or turn Spine exports into rigs with `./woora convert hero.json -o folder`. Run `./woora --help` for every command, and `./woora test` for the tests.

A rig looks like this:

```jsonc
{
  "woora": 1,
  "canvas": [640, 600],
  "images": "layers",
  "bones": {
    "body": { "at": [320, 500], "tip": [320, 270] },
    "head": { "parent": "body", "at": [320, 250], "tip": [320, 100] }
  },
  "layers": [
    { "name": "body", "at": [196, 242], "bind": "body" },
    { "name": "head", "at": [212, 66], "bind": "head" }
  ],
  "clips": {
    "nod": { "length": 2, "loop": true, "tracks": { "head.rot": { "wave": [[4, 1, 0]] } } }
  }
}
```

[SPEC.md](SPEC.md) describes the whole format, the commands and the C# API ([한국어](SPEC.ko.md)).

## Unity

1. Add this line to the `dependencies` in `Packages/manifest.json`. Unity needs [git](https://git-scm.com) on the computer to fetch it.

   ```json
   "com.woora.runtime": "https://github.com/zaffre001/woora.git?path=/unity#v0.5.1",
   ```

2. Copy `rig.json` and its layer folder into `Assets`.
3. Select `rig.json` and choose **Assets > Woora > Make Prefab**.

```csharp
var player = GetComponent<Woora.SkelPlayer>();
player.Play("idle");
player.Set("blink", 1);
player.Wear("outfit", "navy");
```

## Godot

A GDExtension for the standard edition of Godot, without .NET. It is new, has to be built, and has been tested with Godot 4.7.2 on an Apple Silicon Mac and on Linux (x64). It does not export to the web.

1. Run `godot/build.sh`. It needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) and a C toolchain.
2. Copy `godot/addons/woora` into your project's `addons`, then `rig.json` and the output of `./woora atlas rig.json` into one folder of the project.
3. Add a `WooraPlayer` node and choose the rig.

```gdscript
$Hero.play("idle")
$Hero.set_control("blink", 1)
$Hero.wear("outfit", "navy")
```

## In the browser

```bash
web/build.sh --vtuber    # with the demo that follows a face. Needs the .NET 10 SDK and `dotnet workload install wasm-tools`
python3 web/serve.py     # shows the demo to this computer and, over https, to phones in the same network. With --only-here: http://localhost:8080, which OBS takes too
web/publish.sh           # puts the demo on the GitHub Pages of your own copy
```

```js
import { load } from './woora.js'
const figure = await load(canvas, { rig: 'hero/rig.json', atlas: 'hero/atlas.json' })   // atlas.json comes from `woora atlas`
figure.play('idle'); figure.set('blink', 1); figure.wear('outfit', 'navy')
```

In the demo that follows your face, the video stays in the page. The face tracker (MediaPipe) is downloaded when you start it. The browser player is new, so expect its functions to change.

## In ComfyUI

Nodes that rig a finished illustration without an agent. [See-through](https://github.com/jtydhr88/ComfyUI-See-through) splits the picture into parts, and the nodes save them as a layered PSD, write a starting rig with hair physics, blinking, gaze, head turns and an idle loop, check it and draw a video of it. A PSD you already have can go straight to the rig. Install it from ComfyUI-Manager with the Git URL of this repository; no .NET SDK is needed. See [comfyui/README.md](comfyui/README.md).

## For VTubers

An optional module makes a figure follow a face and a voice, in Unity, Godot and the browser, while its clips, hair and cloth play on. Games that only play rigs do not contain it: in Unity it is a second package, and elsewhere a `--vtuber` flag of the build. The lip sync can be fitted to one voice by saying five vowels. A small file beside the rig says which control follows what, and `woora follow` shows the result without a camera. See [The VTuber module](SPEC.md#the-vtuber-module).

To stream with your own character:

1. Give your layered PSD to an agent. [Make a streaming model from your art](docs/vtuber-model.md) ([한국어](docs/vtuber-model.ko.md)) says how to prepare the picture, what to ask for and what to check; the agent follows [its own guide](skills/woora/vtuber.md). Live2D files cannot be opened.
2. You get one file, `hero.woora`, made with `./woora pack hero/rig.json -o hero.woora`.
3. Open that file in the [face page](https://zaffre001.github.io/woora/demo/face.html), connect it to OBS, and put the figure into your scene. The background is transparent, and it needs no plugin and no server. Your model stays on your computer.

## Is it for you?

It fits if an agent does your rigging, you want rigs you can read and diff, and you ship to Unity, Godot or the web.

Look elsewhere if you want to animate by hand in an editor, need to export Spine files or open Live2D ones (woora only reads Spine exports, once, to turn them into rigs), or play animations in another engine. [Rigby2D](https://github.com/jaisurya-dev-art/rigby2d), [Rev2D](https://github.com/RevStudio/Rev2D), [Iki](https://github.com/zeikar/iki) and [Inochi2D](https://github.com/Inochi2D/inochi2d) are open-source projects that cover those cases.

## Status

A personal project, shared as it is. The format may change, and issues may go unanswered.

## License

Code: [MIT](LICENSE). Example art: AI-generated, [CC0](LICENSE-ART.md).
