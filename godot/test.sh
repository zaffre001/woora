#!/bin/bash
# Draws poses in Godot and with `woora view`, and compares the pixels. With --headless it only tries the calls, which needs no screen. Arguments go to Godot. GODOT names the program, if it is not `godot`.
set -e
cd "$(dirname "${BASH_SOURCE[0]}")"; PATH="$PATH:$HOME/.dotnet"; godot="${GODOT:-godot}"; rigs=test/rigs
rm -rf $rigs; mkdir -p $rigs
add() { mkdir -p "$rigs/$1"; cp "$2/rig.json" "$rigs/$1"; ../woora atlas "$2/rig.json" -o "$rigs/$1" >/dev/null; }
pose() { local name="$1" rig="$2" from="$3"; shift 3; ../woora view "$from" "$@" -o "$rigs/$name.want.png" >/dev/null; printf '%s\t%s' "$name" "$rig" >> $rigs/poses.txt; printf '\t%s' "$@" >> $rigs/poses.txt; echo >> $rigs/poses.txt; }
add claude ../examples/claude; add danmu ../danmu; add bear ../examples/bear; add robot ../examples/robot
# the same figure with every way to mix, one of them on a clipped layer
add mixed ../examples/claude; sed -i.bak -e 's/"name": "iris R",/& "blend": "multiply",/' -e 's/"name": "iris L",/& "blend": "add",/' -e 's/"name": "scarf",/& "blend": "multiply",/' -e 's/"name": "star",/& "blend": "screen",/' $rigs/mixed/rig.json
# and with layers seen outside of another: of one that bends, of one fixed to a bone, of one that is hidden, and with other ways to mix
add outside ../examples/claude; out() { sed -i.bak "s/\"name\": \"$1\",/& \"clip\": { \"outside\": \"$2\" }, $3/" $rigs/outside/rig.json; }
out skirt 'leg R'; out 'hair back' scarf; out body 'arm R' '"blend": "multiply",'; out scarf body; out 'hair front' 'hand hair R'; out 'scarf loop' scarf '"blend": "add",'; out star 'hair front' '"blend": "screen",'
sed -i.bak 's/"clip": "eyewhite R"/"clip": { "outside": "eyewhite R" }/' $rigs/outside/rig.json
cp $rigs/mixed/rig.json ../examples/claude/.mixed.json; cp $rigs/outside/rig.json ../examples/claude/.outside.json; trap 'rm -f ../examples/claude/.mixed.json ../examples/claude/.outside.json' EXIT
c=../examples/claude/rig.json
pose rest claude $c --t 0
pose walk claude $c --clip walk --t 0.4
pose speak claude $c --clip speak --t 0.6
pose twinkle claude $c --clip twinkle --t 0.5
pose shy claude $c --clip shy --t 1
pose danmu danmu ../danmu/rig.json --clip idle --t 1.3
pose turned danmu ../danmu/rig.json --set head.turn=12,blink=0.5
pose bear bear ../examples/bear/rig.json --clip flex --t 0.7
pose robot robot ../examples/robot/rig.json --clip pick --t 0.8
pose mixed mixed ../examples/claude/.mixed.json --clip look --t 0.7
pose outside outside ../examples/claude/.outside.json --clip walk --t 0.4
pose outside2 outside ../examples/claude/.outside.json --clip wave --t 1.1
"$godot" --headless --path . --import >/dev/null 2>&1 || true
"$godot" --path . --script test/draw.gd "$@"
