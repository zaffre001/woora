#!/bin/sh
# Makes the GIFs of the feature table in README.md from examples/claude and examples/robot. Needs ffmpeg.
cd "$(dirname "$0")/../.." || exit 1
rig=examples/claude/rig.json out=docs/features
full=200,230,1280,1850 bust=590,300,500,500 head=650,300,380,380 half=190,170,1300,1150
gif() { name=$1; shift; ./woora video $rig --size 260 -o $out/$name.gif "$@" >/dev/null && echo $name; }
gif physics  --clip hop    --crop $full --fps 15
gif wind     --clip breeze --crop $full --fps 15
gif gravity  --clip float  --crop 200,60,1280,2020 --fps 12
gif turn     --clip look   --crop $bust --fps 12
gif face     --clip smile  --crop $head --fps 15
gif mouth    --clip speak  --crop $head --fps 20
gif color    --clip twinkle --crop 590,250,400,400 --fps 20
gif hair     --clip swish  --crop 380,230,920,1200 --fps 15
gif arm      --clip idle   --crop $half --over wave --fps 12
gif feet     --clip sway   --crop $full --fps 15
# a person's arm does not lengthen, so the robot shows this one
(rig=examples/robot/rig.json; gif stretch --clip pick --fps 12)
gif order    --clip shy    --crop $half --fps 15
gif lanes    --clip walk   --crop $full --loops 3 --over wave --fps 15
gif areas    --clip sway   --crop $full --show areas --fps 15
# three outfits, one hop each
t=$(mktemp -d); n=0
for wear in outfit=day,scarf=long outfit=night,scarf=long outfit=night,scarf=none; do
  ./woora video $rig --clip hop --crop $full --fps 12 --size 240 --wear $wear -o $t/$n.mp4 >/dev/null; n=$((n+1)); done
ffmpeg -v error -y -i $t/0.mp4 -i $t/1.mp4 -i $t/2.mp4 -filter_complex \
  "concat=n=3,split[a][b];[a]palettegen[p];[b][p]paletteuse=dither=none:diff_mode=rectangle" -loop 0 $out/outfits.gif && echo outfits
rm -r "$t"
