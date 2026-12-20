#!/bin/sh
# Makes the moving pictures of README.md: those of the feature table from examples/claude and examples/robot, and danmu and ask from videos.
# Needs ffmpeg, Node.js and Chrome (docs/webp.js). Those of Machina were made from GIFs of the game: --fps 10 --quality 35, the wide one --width 800.
cd "$(dirname "$0")/../.." || exit 1
rig=examples/claude/rig.json out=docs/features t=$(mktemp -d)
full=200,230,1280,1850 bust=590,300,500,500 head=650,300,380,380 half=190,170,1300,1150
webp() { node docs/webp.js "$@" || exit 1; }
pic() { name=$1; shift; ./woora video $rig --size 260 -o $t/$name.mp4 "$@" >/dev/null && webp $t/$name.mp4 $out/$name.webp --fps 12 --quality 45; }
pic physics  --clip hop    --crop $full --fps 24
pic wind     --clip breeze --crop $full --fps 24
pic gravity  --clip float  --crop 200,60,1280,2020 --fps 24
pic turn     --clip look   --crop $bust --fps 24
pic face     --clip smile  --crop $head --fps 24
pic mouth    --clip speak  --crop $head --fps 24
pic color    --clip twinkle --crop 590,250,400,400 --fps 24
pic hair     --clip swish  --crop 380,230,920,1200 --fps 24
pic arm      --clip idle   --crop $half --over wave --fps 24
pic feet     --clip sway   --crop $full --fps 24
# a person's arm does not lengthen, so the robot shows this one
(rig=examples/robot/rig.json; pic stretch --clip pick --fps 24)
pic order    --clip shy    --crop $half --fps 24
pic lanes    --clip walk   --crop $full --loops 3 --over wave --fps 24
pic areas    --clip sway   --crop $full --show areas --fps 24
# three outfits, one hop each
n=0
for wear in outfit=day,scarf=long outfit=night,scarf=long outfit=night,scarf=none; do
  ./woora video $rig --clip hop --crop $full --fps 12 --size 240 --wear $wear -o $t/$n.mp4 >/dev/null; n=$((n+1)); done
ffmpeg -v error -y -i $t/0.mp4 -i $t/1.mp4 -i $t/2.mp4 -filter_complex concat=n=3 -crf 12 $t/outfits.mp4 && webp $t/outfits.mp4 $out/outfits.webp --fps 12 --quality 45
rm -r "$t"
webp danmu/idle.mp4 docs/danmu.webp --width 300 --fps 10 --quality 40
webp docs/ask.mp4 docs/ask.webp --width 900 --fps 8 --speed 1.8 --quality 30
