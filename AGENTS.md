# For agents

woora rigs and animates layered 2D characters from a text file and plays them in Unity and Godot.

- **To rig a character with woora**, follow [skills/woora/SKILL.md](skills/woora/SKILL.md). The format is in [SPEC.md](SPEC.md).
- **To change woora itself**, read on.

## Layout

| Path | What |
|---|---|
| `unity/Runtime/Core/` | the core: rig format, bones, physics. Must not use `UnityEngine` |
| `unity/Runtime/`, `unity/Editor/` | the Unity player and the prefab maker |
| `godot/` | the Godot extension (`src/`, built with `build.sh` by NativeAOT), the addon and its test project |
| `cli/` | the commands and the headless renderer |
| `tests/` | small rigs whose answers are known |
| `danmu/`, `examples/` | example rigs |
| `woora`, `woora.cmd` | build when a source changed, then run. `woora.cmd` is for cmd and PowerShell |
| `cli/woora.csproj`, `tests/tests.csproj`, `Directory.Build.props` | the build with the .NET SDK. Without one, `woora` uses the compiler inside Unity |

## Before you finish

1. `./woora test` passes.
2. `./woora check` finds no errors in `danmu/rig.json` and in the `rig.json` of `examples/bear`, `examples/walker`, `examples/robot`, `examples/claude` and `examples/snake`.
3. If drawing or motion could have changed, compare the output of `view`, `sheet` and `shake` from the old and the new build. (`woora diff` compares two rigs, not two builds.)
4. If the core's API or anything in `godot/` changed, run `godot/build.sh` and `godot/test.sh`. GitHub Actions does so on Linux, Windows and Intel Macs, but compares the pictures only on Linux.
5. If the format, a command or the API changed, update both `SPEC.md` and `SPEC.ko.md`, and `skills/woora/SKILL.md` if it mentions it.

GitHub Actions runs 1 and 2 on Linux and Windows. The code is C# 9 with no packages, except Burst in the Unity player, and must also build with the .NET 6 inside Unity. Keep every `.meta` file next to its asset.
