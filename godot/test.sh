#!/bin/bash
# Draws poses in Godot and with `woora view`, and compares the pixels. With --headless it only tries the calls, which needs no screen. Arguments go to Godot. GODOT names the program, if it is not `godot`.
set -e
cd "$(dirname "${BASH_SOURCE[0]}")"; PATH="$PATH:$HOME/.dotnet"; godot="${GODOT:-godot}"; rigs=test/rigs
rm -rf $rigs; mkdir -p $rigs
add() { mkdir -p "$rigs/$1"; cp "$2/rig.json" "$rigs/$1"; ../woora atlas "$2/rig.json" -o "$rigs/$1" >/dev/null; }
pose() { local name="$1" rig="$2" from="$3"; shift 3; ../woora view "$from" "$@" -o "$rigs/$name.want.png" >/dev/null; printf '%s\t%s' "$name" "$rig" >> $rigs/poses.txt; printf '\t%s' "$@" >> $rigs/poses.txt; echo >> $rigs/poses.txt; }
add claude ../examples/claude; add danmu ../danmu; add bear ../examples/bear; add robot ../examples/robot; add snake ../examples/snake; add closet ../examples/closet
[ -f ../examples/claude/follow.json ] && cp ../examples/claude/follow.json $rigs/claude/ # the follow file of claude, for test/follow.gd: only a build with the vtuber part reads it
# an outfit file, with an atlas of its own
mkdir -p $rigs/party; cp ../examples/bear/party/outfit.json $rigs/party; ../woora atlas ../examples/bear/party/outfit.json -o $rigs/party >/dev/null
# the same figure with every way to mix, one of them on a clipped layer
add mixed ../examples/claude; sed -i.bak -e 's/"name": "iris R",/& "blend": "multiply",/' -e 's/"name": "iris L",/& "blend": "add",/' -e 's/"name": "scarf",/& "blend": "multiply",/' -e 's/"name": "star",/& "blend": "screen",/' $rigs/mixed/rig.json
# and with layers seen outside of another: of one that bends, of one fixed to a bone, of one that is hidden, and with other ways to mix
add outside ../examples/claude; out() { sed -i.bak "s/\"name\": \"$1\",/& \"clip\": { \"outside\": \"$2\" }, $3/" $rigs/outside/rig.json; }
out skirt 'leg R'; out 'hair back' scarf; out body 'arm R' '"blend": "multiply",'; out scarf body; out 'hair front' 'hand hair R'; out 'scarf loop' scarf '"blend": "add",'; out star 'hair front' '"blend": "screen",'
sed -i.bak 's/"clip": "eyewhite R"/"clip": { "outside": "eyewhite R" }/' $rigs/outside/rig.json
cp $rigs/mixed/rig.json ../examples/claude/.mixed.json; cp $rigs/outside/rig.json ../examples/claude/.outside.json; trap 'rm -rf ../examples/claude/.mixed.json ../examples/claude/.outside.json ../examples/snake/coat' EXIT
c=../examples/claude/rig.json
pose rest claude $c --t 0
pose walk claude $c --clip walk --t 0.4
pose speak claude $c --clip speak --t 0.6
pose twinkle claude $c --clip twinkle --t 0.5
pose shy claude $c --clip shy --t 1
pose danmu danmu ../danmu/rig.json --clip idle --t 1.3
pose turned danmu ../danmu/rig.json --set head.turn=12,blink=0.5
pose bear bear ../examples/bear/rig.json --clip flex --t 0.7
pose party bear ../examples/bear/rig.json --clip flex --t 0.7 --with ../examples/bear/party/outfit.json
pose robot robot ../examples/robot/rig.json --clip pick --t 0.8
pose snake snake ../examples/snake/rig.json --clip crawl --t 1.6
pose over closet ../examples/closet/rig.json --clip sway --t 0.7 --wear bottom=jeans,top=shirt --tuck top=over
pose tucked closet ../examples/closet/rig.json --clip sway --t 0.7 --wear bottom=skirt,top=tee --tuck top=in
pose cut danmu ../danmu/rig.json --t 0 --cut 'hair front,hair side R,hair side L:280,650,540,670;hair front,hair side R,hair side L:730,640,980,640;hair back:150,760,1130,760' --after 0.5
pose held danmu ../danmu/rig.json --t 0 --grab 'hair side R,hair front:450,790,230,700'
pose welded danmu ../danmu/rig.json --t 0 --weld 'ribbon:hair back' --grab 'hair back:960,640,1180,560'
pose kept danmu ../danmu/rig.json --t 0 --grab 'hair side R,hair front:450,790,230,700' --drop keep --after 0.5
pose mixed mixed ../examples/claude/.mixed.json --clip look --t 0.7
pose outside outside ../examples/claude/.outside.json --clip walk --t 0.4
pose outside2 outside ../examples/claude/.outside.json --clip wave --t 1.1
# a path, an outfit with one of its own, and layers of it seen outside: of the rig, on another page, and of the outfit
mkdir -p ../examples/snake/coat $rigs/coat; cat > ../examples/snake/coat/outfit.json <<'END'
{ "wooraOutfit": 1, "name": "coat", "images": "../layers",
  "bones": { "r1": { "parent": "b6", "at": [300, 60], "tip": [340, 60] }, "r2": { "parent": "r1", "at": [340, 60], "tip": [380, 60] } },
  "paths": { "ribbon": { "points": [[300, 60], [340, 70], [380, 60], [420, 110]], "bind": ["b6", "b7", "b8", "b9"], "bones": ["r1", "r2"] } },
  "layers": [
    { "name": "collar", "image": "head.png", "front": "head", "at": [290, 40], "bind": { "base": "r1", "zones": { "r2": [370, 70, 40, 60] } }, "clip": { "outside": "body" } },
    { "name": "shade", "image": "body.png", "front": "body", "at": [126, 79], "bind": { "base": "b1", "limb": ["b2", "b3", "b4", "b5", "b6", "b7", "b8", "b9", "b10", "b11", "b12", "b13", "b14", "b15", "b16", "b17", "b18", "b19", "b20"], "fade": 38 }, "mesh": 12, "blend": "multiply", "clip": { "outside": "head" } },
    { "name": "crest", "image": "head.png", "front": "collar", "at": [330, 60], "bind": "b7", "clip": { "outside": "collar" } }
  ] }
END
cp ../examples/snake/coat/outfit.json $rigs/coat; ../woora atlas ../examples/snake/coat/outfit.json -o $rigs/coat >/dev/null
pose coat snake ../examples/snake/rig.json --clip crawl --t 1.6 --with ../examples/snake/coat/outfit.json
pose coat2 snake ../examples/snake/rig.json --clip crawl --t 4.1 --with ../examples/snake/coat/outfit.json
"$godot" --headless --path . --import >/dev/null 2>&1 || true
"$godot" --path . --script test/draw.gd "$@"
