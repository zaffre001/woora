# woora: 2D skeletal animation for AI agents and Unity

Rig and animate a layered 2D character (PSD or PNG) with Claude Code, Codex or any agent that has a shell. Open source, MIT.

<img src="docs/danmu.gif" width="300" alt="danmu breathing, looking around and blinking while the hair sways"> <img src="docs/danmu-bones.png" width="400" alt="The same figure with its bones and hair chains drawn on top">

The agent writes one text file, runs commands and checks the result in images and numbers.
There is no editor for people. The same C# core draws on the command line and plays in Unity.

*Woora is from 裏 (ura), the lining hidden inside a garment that gives it its shape.*

## What it does

- **One text file.** Bones, physics, outfits and clips live in `rig.json`, in pixels of the original picture. No vertices or weights to write: they come from the picture's alpha and the bones.
- **Hair and cloth.** Draw a line from root to tip and it becomes a spring chain that lags, stretches and feels wind and gravity.
- **Head turns from one picture.** A head is treated as a rounded volume, so it turns without drawings for each angle.
- **Joints that fix themselves.** Helper joints keep elbows from thinning, swell muscles and let soft parts wobble.
- **IK, eyelid warps, shapes, outfits and texture atlases.** Limbs can lengthen to reach, and outfits can bring their own bones and cloth.
- **Ready for a game.** Play clips on top of each other, hear events, change the drawing order, ask what was hit and attach things to a hand.
- **Deterministic.** Physics runs at a fixed 120 Hz; the same input gives the same output.
- **Made for an agent's loop.** `review` checks, draws and measures a whole rig in one call, in about half a second for the figure above on an 18-core Mac. `diff` tells exactly what an edit changed.
- **Errors meant to be acted on.** Each names its place in the file, the reason and similar names.

<img src="docs/bear.gif" width="280" alt="A bear folding its arms; the elbows stay thick"> <img src="docs/walker.gif" width="200" alt="A figure walking on the spot, its legs driven by IK">

## Requirements

- Linux, macOS or Windows with the [.NET SDK](https://dotnet.microsoft.com/download), 8 or newer. `woora` builds itself the first time and downloads nothing. On a Mac without the SDK it uses the compiler inside Unity instead.
- `ffmpeg`, only for writing videos.
- Unity, only to play rigs in a game. Tested with Unity 6000.2; the package asks for 2021.3 or newer, but older versions have not been tested.

## Use it with an agent

In Claude Code, install the plugin. It brings the tool and a skill that teaches the agent to rig:

```
/plugin install woora --marketplace zaffre001/woora
```

With any other agent, clone this repository and point the agent at [AGENTS.md](AGENTS.md). Then ask for what you want:

> Rig `hero.psd` with woora. Give it an idle clip with breathing, blinking and swaying hair, and show me a video.

## Try it

```bash
git clone https://github.com/zaffre001/woora && cd woora
./woora review examples/bear/rig.json -o review.png    # every control, clip and shake in one report and one picture
./woora diff before.json after.json -o diff.png        # what an edit changed, and what it left alone
./woora view danmu/rig.json --set head.turn=12 --show bones -o view.png
```

In cmd and PowerShell, write `.\woora.cmd` instead of `./woora`. PowerShell splits values at commas, so quote them: `--show "bones,grid"`.

Start from your own art with `./woora import picture.psd -o folder`. Run `./woora --help` for every command, and `./woora test` for the tests.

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

1. Add the package to `Packages/manifest.json`: `"com.woora.runtime": "file:/path/to/woora/unity"`.
2. Copy `rig.json` and its layer folder into `Assets`.
3. Select `rig.json` and choose **Assets > Woora > Make Prefab**.

```csharp
var player = GetComponent<Woora.SkelPlayer>();
player.Play("idle");
player.Set("blink", 1);
player.Wear("outfit", "navy");
```

## Is it for you?

It fits if an agent does your rigging, you want rigs you can read and diff, and you ship to Unity.

Look elsewhere if you want to animate by hand in an editor, need to open or export Spine or Live2D files (woora does neither), or play animations on the web or in another engine. [Rigby2D](https://github.com/jaisurya-dev-art/rigby2d), [Rev2D](https://github.com/RevStudio/Rev2D), [Iki](https://github.com/zeikar/iki) and [Inochi2D](https://github.com/Inochi2D/inochi2d) are open-source projects that cover those cases.

## Status

A personal project, shared as it is. The format may change, and issues may go unanswered.

## License

Code: [MIT](LICENSE). Example art: AI-generated, [CC0](LICENSE-ART.md).
