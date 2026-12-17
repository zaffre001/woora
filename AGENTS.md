# For agents

woora rigs and animates layered 2D characters from a text file and plays them in Unity.

- **To rig a character with woora**, follow [skills/woora/SKILL.md](skills/woora/SKILL.md). The format is in [SPEC.md](SPEC.md).
- **To change woora itself**, read on.

## Layout

| Path | What |
|---|---|
| `unity/Runtime/Core/` | the core: rig format, bones, physics. Must not use `UnityEngine` |
| `unity/Runtime/`, `unity/Editor/` | the Unity player and the prefab maker |
| `cli/` | the commands and the headless renderer |
| `tests/` | small rigs whose answers are known |
| `danmu/`, `examples/` | example rigs |
| `woora` | builds when a source changed, then runs |

## Before you finish

1. `./woora test` passes.
2. `./woora check` finds no errors in `danmu/rig.json`, `examples/bear/rig.json` and `examples/walker/rig.json`.
3. If drawing or motion changed, compare `view` or `sheet` from before and after.
4. If the format, a command or the API changed, update both `SPEC.md` and `SPEC.ko.md`, and `skills/woora/SKILL.md` if it mentions it.

The code is C# 9 with no packages. Keep every `.meta` file next to its asset.
