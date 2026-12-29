# For agents

woora rigs and animates layered 2D characters from a text file and plays them in Unity and Godot.

- **To rig a character with woora**, follow [skills/woora/SKILL.md](skills/woora/SKILL.md). The format is in [SPEC.md](SPEC.md).
- **To make a VTuber model** that follows a face on a stream, follow [skills/woora/vtuber.md](skills/woora/vtuber.md).
- **To work through the notes** that a person left on a figure with `woora ask`, follow "Notes from the person" in [SKILL.md](skills/woora/SKILL.md).
- **To change woora itself**, read on.

## Layout

| Path | What |
|---|---|
| `unity/Runtime/Core/` | the core: rig format, bones, physics. Must not use `UnityEngine` |
| `unity/Runtime/`, `unity/Editor/` | the Unity player and the prefab maker |
| `unity-vtuber/` | the VTuber module, a Unity package of its own: follows a face and a voice. `Runtime/Core/` must not use `UnityEngine`, and nothing in `unity/` or in a default build of `godot/` and `web/` may contain it |
| `godot/` | the Godot extension (`src/`, built with `build.sh` by NativeAOT), the addon and its test project |
| `web/` | the browser runtime (`woora.js`, `Bridge.cs`), its demos (`demo/`) and the site (`site/`). `build.sh` builds it with the demos, `pack.sh` makes the zip of a release, `test.py` draws poses with that zip in Chrome, and `publish.sh` puts the pages on GitHub Pages |
| `cli/` | the commands and the headless renderer. `Notes.cs` is `ask` and `notes`, `NotesPage.cs` the page of `ask`: one C# string, so no double quotes in it. `Source.cs` is a rig as text with the place of each value and who names whom, `Edit.cs` is `get` and `set` on top of it: a new key of the format that names a bone or a layer goes into the tables in `Source.cs` |
| `tests/` | small rigs whose answers are known |
| `tests/unity/` | the check of the Unity player: `test.sh` makes Unity projects in `.build/unity-check` with the examples, and runs `Check.cs` in the editor and `Run.cs` in Play Mode, in a built player, with `ios` in the iOS Simulator, with `iphone` on a real one and with `android` on the Android phone or emulator that `adb` finds. `Urp.cs` and `Follow.cs` add URP and the VTuber module, `Speed.cs` measures the time of a frame with 1, 10 and 50 figures on a phone |
| `comfyui/` | ComfyUI nodes: See-through's parts to a layered PSD (`parts.py`, `layers.py`, `psd.py`), with less memory on a Mac (`lowmem.py`), a PSD to a rig by its layer names (`rigger.py`), and a video. Python; they run the `woora` of this clone, or fetch the release's build of it when nothing can build it (`program.py`, the only file that starts a program of woora or downloads; `python3 tests/nodes.py` checks it without ComfyUI) |
| `__init__.py`, `pyproject.toml`, `requirements.txt`, `.comfyignore` | the nodes as ComfyUI-Manager and the Comfy Registry install them: the whole repository in `custom_nodes`, less what `.comfyignore` leaves out |
| `.github/workflows/release.yml` | on each release: builds `woora` for each system ahead of time (NativeAOT) and attaches it with the Godot addon and the browser runtime, then publishes the nodes to the Comfy Registry |
| `.github/version.sh` | the version of woora, which stands in many files: `version.sh 0.7.0` writes it everywhere, `--check` finds places that do not agree. A new place that names it belongs into `places` and the `sed` there |
| `.github/sign-mac.sh` | signs and notarizes for macOS what a release carries, with secrets of the repository that its head lists |
| `danmu/`, `examples/` | example rigs |
| `woora`, `woora.cmd` | build when a source changed, then run. `woora.cmd` is for cmd and PowerShell |
| `cli/woora.csproj`, `tests/tests.csproj`, `Directory.Build.props` | the build with the .NET SDK. Without one, `woora` uses the compiler inside Unity |

## Before you finish

1. `./woora test` passes.
2. `./woora check` finds no errors in `danmu/rig.json` and in the `rig.json` of `examples/bear`, `examples/walker`, `examples/robot`, `examples/claude`, `examples/snake` and `examples/closet`. Also `./woora check danmu/rig.json --map danmu/gesture.json`, the only file in the repository that reads a body and wears a skin from a link.
3. If drawing or motion could have changed, compare the output of `view`, `sheet` and `shake` from the old and the new build. (`woora diff` compares two rigs, not two builds, and `woora match` a rig with its original picture.)
4. If the core's API or anything in `godot/` changed, run `godot/build.sh` and `godot/test.sh`, also with `build.sh --vtuber` if the module changed. GitHub Actions does so on Linux, Windows and Intel Macs, and compares the pictures there in the Compatibility renderer.
5. If anything in `unity/` or `unity-vtuber/` changed, and always before a release, run `tests/unity/test.sh builtin urp ios` on a Mac with Unity, its iOS module and Xcode, or without `ios` on another computer with Unity. It makes prefabs of the examples, draws them in the editor, in Play Mode and in a built player that runs in batch mode, in the built-in pipeline and in URP, then with IL2CPP in the iOS Simulator, and compares each picture with `woora view`. It also sends a face to the VTuber module. With `iphone` it does the same on a real iPhone, signed with the team of Xcode, and takes the app off again: ask its owner first. With `android` it builds an APK and runs it on the phone or emulator that `adb` finds. If it finds none, it says `NOT RUN`: then do not write that Android was tested. It fails if a figure is not drawn or Unity logs an error or an exception. GitHub's own runners have no Unity licence, so nothing else runs the Unity player: 0.5.0 shipped one that threw as soon as it was built. `.github/workflows/unity.yml` runs this check on a push to main and when a release is published, attaches danmu as the built player drew her to the release and says so at the end of its notes, but only where the maintainer has registered a computer with Unity as a runner and set the variable `UNITY_RUNNER` to `on`: look whether it ran. The oldest Unity that the package asks for is 2021.3: if the player used something new of Unity, also run `builtin urp` with `UNITY` set to the program of a 2021.3. Say in the release notes where it ran, and with which Unity.
6. If the format, a command or the API changed, update `SPEC.md`, `SPEC.ko.md` and `SPEC.ja.md`, and `skills/woora/SKILL.md` if it mentions it. For anything a VTuber model uses, also `skills/woora/vtuber.md` and `docs/vtuber-model.md`, `docs/vtuber-model.ko.md` and `docs/vtuber-model.ja.md`.
7. If the page of `woora ask` changed, use it in a browser, with `?lang=en`, `?lang=ko` and `?lang=ja`: draw, save a note, change the rig, answer the note. No test opens it. Every text on it stands there in all three languages, and it must never write to the rig.

8. If the core's API or anything in `web/` but the pages of `demo/` and `site/` changed, run `web/pack.sh` and `web/test.py`. GitHub Actions does so on Linux.

GitHub Actions runs 1 and 2 on Linux and Windows. The code is C# 9 with no packages, except Burst in the Unity player, and must also build with the .NET 6 inside Unity. Keep every `.meta` file next to its asset.
