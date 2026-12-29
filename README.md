# woora: 2D skeletal animation for AI agents, Unity and Godot

**woora is an open-source (MIT) tool that lets an AI agent rig and animate a layered 2D character.** Give a PSD or a folder of PNGs to Claude Code, Codex or any agent that has a shell. The agent writes one text file, runs commands and checks the result in images and numbers. The character then plays in Unity, Godot or the browser, or follows your face on a stream as a VTuber model.

**You direct, the agent rigs.** Instead of a visual editor, woora has a page where you draw on the character and say what should change. The agent makes the change. [See how](#you-direct-the-agent-rigs).

| The character | Its bones and hair chains |
|---|---|
| ![danmu breathing, looking around and blinking while the hair sways](docs/danmu.webp) | ![The same character with its bones and hair chains drawn on top](docs/danmu-bones.png) |

**[Try it in the browser](https://zaffre001.github.io/woora/demo/)**, let the character [follow your face](https://zaffre001.github.io/woora/demo/face.html) with the webcam, or play [Christmas jelly](https://zaffre001.github.io/woora/demo/jelly/), a small game whose emoji are rigged automatically in the page.

## You direct, the agent rigs

[![On the page of woora ask, a person pauses the character, circles her face and writes "Make her smile here, eyes gently closed". The agent edits the rig, the page updates, and an answer appears under the note](docs/ask.webp)](docs/ask.mp4)

*Sped up. Click for the [video](docs/ask.mp4).*

There are no timelines, curves or weights for you to learn. You look at the result and say what you want, and the agent does the editing:

1. **You mark it.** Say "open woora ask" to your agent, or run `./woora ask hero/rig.json`. A page opens in your browser. Pause the character, draw on the spot and write what should change, such as "More breeze in the hair". Then tell the agent that you have saved your notes.
2. **The agent reads it.** `woora notes` gives it your words, a picture with your drawing, the clip and the time, and the layers and bones under the drawing.
3. **The agent edits the rig.** The page updates by itself, and an answer to each note says what is different now.

The page itself never changes the rig, so you can play clips and try outfits, faces and poses freely. It runs on your computer and only your computer can open it.

## Where to start

| You want to | Go to |
|---|---|
| rig a character with an agent | [Quick start](#quick-start) |
| tell the agent what to change by drawing on the character | [You direct, the agent rigs](#you-direct-the-agent-rigs) |
| see what it can do | [Features](#features) |
| play a rig in a game or a web page | [Unity](#unity), [Godot](#godot), [Browser](#browser) |
| make a VTuber model from a PSD, for OBS | [VTuber models](#vtuber-models) |
| start from one finished picture, without layers | [Only one picture?](#only-one-picture) |
| rig one finished illustration without an agent | [ComfyUI](#comfyui) |
| check whether another tool fits you better | [Compared with other tools](#compared-with-other-tools) |
| look up the format, the commands or the API | [SPEC.md](SPEC.md) ([한국어](SPEC.ko.md), [日本語](SPEC.ja.md)) |

## Quick start

You need layered art, with each moving part on its own layer ([only one picture?](#only-one-picture)), and the [.NET SDK](https://dotnet.microsoft.com/download), 8 or newer. [Requirements](#requirements) lists ways to run woora without it.

**In Claude Code**, install the plugin. It includes the tool and a skill that teaches the agent how to rig:

```
/plugin install woora --marketplace zaffre001/woora
```

**With Codex or any other agent**, clone this repository and point the agent at [AGENTS.md](AGENTS.md).

**With the [skills](https://skills.sh) CLI**, which installs a skill into Claude Code, Codex, Cursor and others:

```
npx skills add zaffre001/woora
```

This installs the skill alone. The agent then asks before it clones this repository for the tool.

Then ask for what you want:

> Rig `hero.psd` with woora. Give it an idle clip with breathing, blinking and swaying hair, and show me a video.

When you see the result and want something changed, say "open woora ask" and [draw on the character](#you-direct-the-agent-rigs).

**To try the commands yourself:**

```bash
git clone https://github.com/zaffre001/woora && cd woora
./woora review examples/bear/rig.json -o review.png
./woora view danmu/rig.json --set head.turn=12 --show bones -o view.png
```

In cmd and PowerShell, write `.\woora.cmd` instead of `./woora`. PowerShell splits values at commas, so quote them: `--show "bones,grid"`.

### Only one picture?

[See-through](https://github.com/shitagaki-lab/see-through) is a free AI model that splits one anime-style picture of a character into layers and paints what was hidden. Its authors run it in the browser, so there is nothing to install:

1. Open [their demo on Hugging Face](https://huggingface.co/spaces/24yearsold/see-through-demo) and upload your picture. **It goes to their server**, so do this only with art that you may share that way.
2. Tick **Split arms, eyes and ears into left/right layers**, leave **Resolution** at 768, and press **Run**.
3. After a few minutes, download the layered PSD.
4. Give it to your agent, together with the original:

> `hero.psd` was split from `hero.png` with See-through. Rig it with woora. Give it an idle clip with breathing, blinking and swaying hair, and show me a video.

If a part is broken, try another **Seed**. Free use is limited: the authors speak of one or two pictures a day with a free Hugging Face account. For more pictures, or to keep them on your computer, run See-through in [ComfyUI](#comfyui). What it paints behind the hair or the arms is a guess, so look at it before you use it. The [model](https://huggingface.co/layerdifforg/seethroughv0.0.2_layerdiff3d) has a license of its own, OpenRAIL++, which rules out some uses.

## How it works

1. `woora import hero.psd -o hero` writes the layers and a starter `rig.json`. `woora convert` turns Spine exports into rigs instead.
2. The agent edits `rig.json`: bones, then hair, eyes, mouth and clips. Coordinates are pixels in the original picture. You never write vertices or weights; woora works them out from the picture's alpha and the bones.
3. `woora review` checks, draws and measures the whole rig in one call, in about half a second for the character above on an 18-core Mac. Errors give the location in the file, the reason and similar names.
4. `woora diff` shows exactly what an edit changed, and `woora match` shows where the character differs from its original picture.
5. `woora video` writes an mp4, a GIF or a transparent WebM, and `woora atlas` packs the layers for a game.

A complete small rig:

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

Physics runs at a fixed 120 Hz, and the same input gives the same output. Run `./woora --help` for every command.

## Features

**Hair and cloth**

- A line from root to tip becomes a spring chain that lags, stretches and feels wind and gravity. Several chains can move together as one mass, described in words: `"long heavy silky"`.
- You can bend a lock with a finger, and it swings back or keeps the new shape ([try it](https://zaffre001.github.io/woora/demo/bend/)). You can cut moving hair or cloth with a stroke and weld the pieces back on ([try it](https://zaffre001.github.io/woora/demo/cut/)).

**Faces**

- A head turns from one picture, because it is treated as a rounded volume. For a face up close, key forms as in Live2D set the outline and the features for each angle.
- Warps close the eyelids. Lips bend without getting thinner, and opening the mouth reveals the tongue instead of stretching it.
- A small script makes a character look around, breathe, blink and react when you stroke its head or poke its cheek ([try it](https://zaffre001.github.io/woora/demo/alive/)).

**Bodies**

- Helper joints keep elbows from thinning, swell muscles and let soft parts wobble.
- IK limbs reach for a target and can stretch. Bones can follow a curve, as in a snake or a tank track.
- Lattices bend an area and can be nested. Keys can move, rotate, scale, skew and tint any layer, with the easings you know from tween libraries.

**Clothes**

- Outfits can bring their own bones and cloth, and a game can load new ones from separate files at runtime.
- The order you dress in matters: put trousers on over a shirt and the shirt is tucked in, or put the shirt on last and it hangs over them ([try it](https://zaffre001.github.io/woora/demo/closet/)).

**In a game**

- Clips play on top of each other. A game can listen for events, change the drawing order, test for hits and attach items to a hand.

### One clip for each feature

| | | |
|---|---|---|
| ![Hair and cloth](docs/features/physics.webp)<br>**Hair and cloth**<br>`chains`: a line from root to tip<br>`hop` | ![Wind](docs/features/wind.webp)<br>**Wind**<br>the `wind` track<br>`breeze` | ![Gravity](docs/features/gravity.webp)<br>**Gravity**<br>the `gravity` track, 0 to -1<br>`float` |
| ![Head turn with key forms](docs/features/turn.webp)<br>**Head turn from one picture**<br>`forms`: a look for each angle<br>`look` | ![Blinking and smiling](docs/features/face.webp)<br>**Blinking and smiling**<br>`warps` for the lids, another drawing of the mouth swapped in while the eyes are shut<br>`smile` | ![Raised arm](docs/features/arm.webp)<br>**Raised arm**<br>another drawing of the arm, a `hidden` layer that takes over<br>`wave` |
| ![Feet that stay put](docs/features/feet.webp)<br>**Feet that stay put**<br>an `aim` helper with `stretch`, from hip to ankle<br>`sway` | ![Stretching arm](docs/features/stretch.webp)<br>**Stretching arm**<br>`stretch` on the `ik`<br>`pick` in [examples/robot](examples/robot/rig.json) | ![Hand behind the hair, then in front](docs/features/order.webp)<br>**Hand behind the hair, then in front**<br>`order` in the clip<br>`shy` |
| ![Waving while walking](docs/features/lanes.webp)<br>**Waving while walking**<br>nothing to set up: `--over wave`, or `Play("wave", lane: 1)`<br>`walk` + `wave` | ![Outfits](docs/features/outfits.webp)<br>**Outfits**<br>`skins`; `with` switches off the scarf's physics too<br>`hop` | ![Hit areas and attachment points](docs/features/areas.webp)<br>**Hit areas and attachment points**<br>`areas`, `points`; seen with `--show areas`<br>`sway` |
| ![Speaking](docs/features/mouth.webp)<br>**A mouth that opens**<br>`openings`: the two lips, the inside of the mouth and the tongue<br>`speak` | ![The star turns and lights up](docs/features/color.webp)<br>**Keys for rotation, size and colour**<br>`star.spin`, `star.scaleX`, `star.glow`<br>`twinkle` | ![Hair and skirt move as masses](docs/features/hair.webp)<br>**Hair that moves as one mass**<br>`hair`: chains, `"long light silky"`, and the face area to avoid<br>`swish` |

The last line of each cell is the clip. All but one use the same generated character and the same file, [examples/claude/rig.json](examples/claude/rig.json), a fan's personification of Claude that is not made or endorsed by Anthropic. [docs/features/make.sh](docs/features/make.sh) makes all fifteen.

## Used in a game

Machina, a card game made in Unity, animates all forty of its character cards with woora. Each card is a finished illustration: [See-through](https://github.com/jtydhr88/ComfyUI-See-through) split it into parts in ComfyUI, the [nodes in `comfyui/`](comfyui/README.md) wrote its rig and idle loop, and the game plays it with the Unity package.

![Five cards from Machina breathing and blinking with swaying hair](docs/machina.webp)

![The first card, and the same card with its bones and hair chains drawn on top](docs/machina-bones.webp)

## Play a rig

### Unity

1. Add this line to the `dependencies` in `Packages/manifest.json`. Unity needs [git](https://git-scm.com) on the computer to fetch it.

   ```json
   "com.woora.runtime": "https://github.com/zaffre001/woora.git?path=/unity#v0.7.1",
   ```

2. Copy `rig.json` and its layer folder into `Assets`.
3. Select `rig.json` and choose **Assets > Woora > Make Prefab**.

```csharp
var player = GetComponent<Woora.SkelPlayer>();
player.Play("idle");
player.Set("blink", 1);
player.Wear("outfit", "navy");
```

### Godot

A GDExtension for the standard edition of Godot, without .NET. It is new. Its pictures have been checked with Godot 4.7.2 on Apple Silicon and Intel Macs, on Windows (x64) and on Linux (x64). It does not export to the web or to phones.

1. Download `woora-godot.zip` from a [release](https://github.com/zaffre001/woora/releases), 0.7.0 or newer, and unpack it in your project, so that you have `addons/woora`. It holds the libraries for Windows (x64), Linux (x64) and macOS. To build it yourself instead, run `godot/build.sh` in a clone, which needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) and a C toolchain, and copy `godot/addons/woora`.
2. Copy `rig.json` and the output of `./woora atlas rig.json` into one folder of the project.
3. Add a `WooraPlayer` node and choose the rig.

```gdscript
$Hero.play("idle")
$Hero.set_control("blink", 1)
$Hero.wear("outfit", "navy")
```

### Browser

The same core as WebAssembly, about 1 MB to download, drawn with WebGL 2. It is new, so expect the API to change.

1. Download `woora-web.zip` from a [release](https://github.com/zaffre001/woora/releases), 0.7.0 or newer, and put `woora.js` and the folder `_framework` on your web server.
2. Put `rig.json` and the output of `./woora atlas rig.json` beside them, for example in `hero/`.
3. Load the figure into a canvas:

```js
import { load } from './woora.js'
const figure = await load(canvas, { rig: 'hero/rig.json', atlas: 'hero/atlas.json' })   // atlas.json comes from `woora atlas`
figure.play('idle'); figure.set('blink', 1); figure.wear('outfit', 'navy')
```

The zip does not include the [VTuber module](#vtuber-models). To build the runtime yourself, with the demos:

```bash
web/build.sh --vtuber    # includes the face-tracking demo. Needs the .NET 10 SDK and `dotnet workload install wasm-tools`
python3 web/serve.py     # serves the demo to this computer and, over https, to phones on the same network. With --only-here: http://localhost:8080, which also works in OBS
web/publish.sh           # publishes the demo to GitHub Pages on your own fork
```

## VTuber models

woora makes a streaming model from a layered PSD without Live2D. It follows your face and voice while its clips, hair and cloth keep moving, and it shows in OBS with a transparent background. No plugin or server is needed.

1. Give your PSD to an agent. [Make a streaming model from your art](docs/vtuber-model.md) ([한국어](docs/vtuber-model.ko.md), [日本語](docs/vtuber-model.ja.md)) explains how to prepare the picture, what to ask for and what to check. The agent follows [its own guide](skills/woora/vtuber.md).
2. You get one file, `hero.woora`, made with `./woora pack hero/rig.json -o hero.woora`.
3. Open that file in the [face page](https://zaffre001.github.io/woora/demo/face.html), connect it to OBS, and add the character to your scene.

You can calibrate the lip sync to your voice by saying five vowels. A small file next to the rig maps your face to the rig's controls, and `woora follow` shows the result without a camera.

The same module works in Unity and Godot. Games that only play rigs do not include it: in Unity it is a separate package, and elsewhere it is the `--vtuber` build flag. See [The VTuber module](SPEC.md#the-vtuber-module).

## ComfyUI

Nodes that rig a finished illustration without an agent. [See-through](https://github.com/jtydhr88/ComfyUI-See-through) splits the picture into parts. The nodes save them as a layered PSD, write a starter rig with hair physics, blinking, gaze, head turns and an idle loop, check it and render a video. If you already have a PSD, you can go straight to rigging.

Install it from ComfyUI-Manager with the Git URL of this repository; no .NET SDK is needed. See [comfyui/README.md](comfyui/README.md).

## Compared with other tools

woora fits if an agent does your rigging, you want rigs you can read and diff, and you ship to Unity, Godot or the web. Look elsewhere if you want to animate by hand, need to export Spine files or open Live2D files, or use another engine.

| Tool | Choose it over woora if |
|---|---|
| [Rev2D](https://github.com/RevStudio/Rev2D) (MIT) | you want an agent with an MCP server and a live editor alongside it, or need to export to Spine |
| [Rigby2D](https://github.com/jaisurya-dev-art/rigby2d) (Apache-2.0) | you want to animate by hand in a full editor, or need Phaser, Defold or Cocos Creator |
| [OpenBone](https://github.com/UXCentury/open-bone) (MIT) | you want an editor with state machines, or need Flutter, Swift or libGDX |
| [Iki](https://github.com/zeikar/iki) (MIT) | you want a talking avatar in a web page, drawn from a sentence or cut from one picture |
| [Inochi2D](https://github.com/Inochi2D/inochi2d) (BSD-2-Clause) | you rig VTuber models by hand and want an open format for them |
| Spine, Live2D Cubism | your team already works in them, or a customer asks for their files |

Based on each project's own pages in December 2026.

## Questions

**Can woora open Live2D or Spine files?** It cannot open Live2D files, but it can use the PSD a model was made from. `woora convert` turns Spine exports (`.json`, `.skel`) into woora rigs, a one-time conversion. woora does not export to either format.

**Can it use a flat image?** Not directly. Split it into layers first, by hand or with See-through, [in the browser](#only-one-picture) or in [ComfyUI](#comfyui).

**Is it free for commercial games?** Yes. The code is under the MIT license. The agent you use may cost money.

**Does my art leave my computer?** woora itself sends nothing. An AI agent does send your pictures to the company that runs it, so check that your agreement with the artist allows that.

**Which agents work with it?** Any agent that can run commands and look at images. There is a plugin for Claude Code; others follow [AGENTS.md](AGENTS.md).

## Requirements

- Linux, macOS or Windows with the [.NET SDK](https://dotnet.microsoft.com/download), 8 or newer. On a Mac without the SDK, `woora` uses the compiler inside Unity instead.
- Without either, use the prebuilt `woora` for your system from a [release](https://github.com/zaffre001/woora/releases) (Linux x64, Windows x64, macOS on Apple silicon or Intel). Run it as it is, or put it in `.build/bin` in your clone, where `./woora` will find it.
- `ffmpeg`, only for writing videos.
- Unity 2021.3 or newer, only to play rigs in a game. Tested with Unity 6000.2 on an Apple Silicon Mac, in the built-in pipeline and in URP with its usual and its 2D renderer, and with IL2CPP in the iOS Simulator and on an iPhone 17 Pro (iOS 27, URP). An app for Android (IL2CPP, ARM64) has been built, but not run. It has not been tested on Windows or in HDRP. Unity 2021.3 (2021.3.45f2) has been tested on the same Mac in both pipelines, but not with IL2CPP or on a phone. The versions between the two have not been tested.

### What it runs and downloads

- `./woora` builds itself from the C# in this repository the first time and after a change, into `.build`. It downloads nothing and works only with files on your computer.
- The plugin for Claude Code contains one skill, with no hooks and no MCP server. The skill tells the agent to ask you before it installs anything.
- The ComfyUI nodes download a prebuilt `woora` from a release if your computer cannot build it.
- The page that follows your face downloads a face tracker (MediaPipe) when you start it. The video never leaves the page.
- `godot/build.sh` downloads Microsoft's ahead-of-time compiler from NuGet the first time.

## Documentation

- [SPEC.md](SPEC.md) ([한국어](SPEC.ko.md), [日本語](SPEC.ja.md)): the format, the commands and the API for C#, Godot and the browser
- [skills/woora/SKILL.md](skills/woora/SKILL.md): how an agent rigs a character, step by step
- [docs/vtuber-model.md](docs/vtuber-model.md) ([한국어](docs/vtuber-model.ko.md), [日本語](docs/vtuber-model.ja.md)): a streaming model from your art
- [comfyui/README.md](comfyui/README.md): the ComfyUI nodes
- [AGENTS.md](AGENTS.md): how to change woora itself

## Status

This is a personal project, shared as is, and the format may change.

**What are you making, and where are you stuck?** [Say so in an issue](https://github.com/zaffre001/woora/issues/new?template=tell.yml), in English, Korean or Japanese. What people ask for decides what comes next. An answer can take a while.

*Woora is from 裏 (ura), the lining hidden inside a garment that gives it its shape.*

## License

Code: [MIT](LICENSE). Example art: AI-generated, [CC0](LICENSE-ART.md), except the cards from Machina and the emoji of Christmas jelly.
