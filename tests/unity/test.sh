#!/bin/bash
# Runs the Unity player for real, which nothing else does before a release: makes prefabs of the examples with Make Prefab, then draws them
# in the editor, in Play Mode and in a built player that runs in batch mode, and compares each picture with that of `woora view`.
# Fails if a figure is not built or not drawn, if Unity logs an error or an exception, or if a picture differs.
# Needs Unity with a licence, and a screen's graphics (no -nographics). UNITY names the editor program if it is not the newest in Unity Hub.
# --no-build leaves out the player. The figures are those of `add` below; the check itself is Check.cs (editor) and Run.cs (Play Mode, player). The project, logs and pictures are in .build/unity-check.
set -e
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"; repo="$(cd "$here/../.." && pwd)"; proj="$repo/.build/unity-check"; out="$proj/out"
unity="${UNITY:-$(ls -d /Applications/Unity/Hub/Editor/*/Unity.app/Contents/MacOS/Unity "$HOME"/Unity/Hub/Editor/*/Editor/Unity 2>/dev/null | sort -V | tail -1)}"
[ -x "$unity" ] || { echo "no Unity found: install it with Unity Hub, or set UNITY to the editor program"; exit 1; }
build=1; for a in "$@"; do case "$a" in --no-build) build=0;; *) echo "unknown option $a"; exit 1;; esac; done

rm -rf "$out"; mkdir -p "$out/want" "$proj/Assets/Editor" "$proj/Assets/Check" "$proj/Assets/Rigs" "$proj/Packages"
cp "$here/Check.cs" "$proj/Assets/Editor/"; cp "$here/Run.cs" "$proj/Assets/Check/"
printf '{ "dependencies": { "com.woora.runtime": "file:%s/unity" } }\n' "$repo" > "$proj/Packages/manifest.json"
# a figure: its rig and layers in Assets/Rigs/<name>, and the picture of woora view in the pose that the check gives it
add() {
  local name="$1" from="$repo/$2" clip="$3" t="$4"; mkdir -p "$proj/Assets/Rigs/$name"
  cp "$from/rig.json" "$proj/Assets/Rigs/$name/"; rsync -a --delete --exclude '*.meta' "$from/layers/" "$proj/Assets/Rigs/$name/layers/"
  "$repo/woora" view "$from/rig.json" --clip "$clip" --t "$t" -o "$out/want/$name.png" >/dev/null; printf '%s\t%s\t%s\n' "$name" "$clip" "$t" >> "$out/cases.txt"
}
add bear examples/bear flex 0.7
add robot examples/robot pick 0.8
add danmu danmu idle 1.3
add claude examples/claude walk 0.4
add snake examples/snake crawl 1.6
add closet examples/closet sway 0.7
add walker examples/walker step 0.5

# runs a program, and stops it after so many seconds: a Unity that waits for a licence or a dialog would wait for ever
limit() { local secs="$1"; shift; "$@" & local pid=$!; ( sleep "$secs"; kill $pid 2>/dev/null && echo "stopped after $secs s" ) 2>/dev/null & local dog=$!; local s=0; wait $pid || s=$?; pkill -P $dog sleep 2>/dev/null || true; wait $dog 2>/dev/null || true; return $s; }

args=(-batchmode -projectPath "$proj" -executeMethod WooraCheck.Check.Run -logFile "$out/editor.log" -wooraOut "$out"); [ $build = 1 ] || args+=(-wooraNoBuild)
echo "Unity: $unity"; echo "editor, Play Mode$([ $build = 1 ] && echo " and the build") (log: $out/editor.log) ..."
status=0; limit 1800 "$unity" "${args[@]}" || status=$?
cat "$out/report.txt" 2>/dev/null || echo "no report: see $out/editor.log"
[ $status = 0 ] && grep -qx PASSED "$out/report.txt" || { echo "the editor or Play Mode failed (exit $status)"; exit 1; }

if [ $build = 1 ]; then
  player="$(ls "$out"/player/WooraCheck.app/Contents/MacOS/* "$out"/player/WooraCheck.exe "$out"/player/WooraCheck 2>/dev/null | head -1)"
  [ -n "$player" ] || { echo "no player was built"; exit 1; }
  echo "player in batch mode (log: $out/player.log) ..."
  status=0; limit 300 "$player" -batchmode -logFile "$out/player.log" -wooraReport "$out/player.txt" >/dev/null || status=$?
  cat "$out/player.txt" 2>/dev/null || echo "no report: see $out/player.log"
  [ $status = 0 ] && grep -q "player: PASSED" "$out/player.txt" || { echo "the player failed (exit $status)"; exit 1; }
fi
echo "all good"
