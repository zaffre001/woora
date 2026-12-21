#!/bin/sh
# Builds the browser runtime and the demo into .build/web-site. Needs the .NET 10 SDK with `dotnet workload install wasm-tools`.
# The code is interpreted: 0.9 MB to download. --fast compiles it ahead of time: 1.8 MB, and a frame costs a third.
# --vtuber adds the face demo and the vtuber module (a figure that follows a face and a voice). Without it neither is in the build, not even in the code.
set -e
cd "$(dirname "$0")/.."; aot=false; vt=false; out=.build/web-site
for a in "$@"; do case $a in --fast) aot=true; out=.build/web-fast ;; --vtuber) vt=true ;; *) echo "unknown option: $a (--fast, --vtuber)" >&2; exit 2 ;; esac; done
PATH="$HOME/.dotnet:$PATH"; export PATH
rm -rf "$out" .build/web-publish; dotnet publish web/woora-web.csproj -c Release -p:Aot=$aot -p:Vtuber=$vt -o .build/web-publish -v quiet -nologo
mkdir -p "$out/demo/claude"; cp -R .build/web-publish/wwwroot/_framework web/woora.js "$out"; cp web/demo/index.html "$out/demo"
if [ $vt = true ]; then
  cp web/vtuber/*.js "$out"; cp web/demo/face.html web/demo/obs.html web/demo/figure.js "$out/demo"
  ./woora pack examples/claude/rig.json --crop 520,230,640,770 -o "$out/demo/claude/claude.woora" >/dev/null
else
  sed 's|<span data-vtuber>.*</span>||' web/demo/index.html > "$out/demo/index.html"   # no face demo, so no link to it
fi
cp -R web/demo/jelly web/demo/closet web/demo/cut web/demo/bend web/demo/alive "$out/demo"; ./woora atlas danmu/rig.json -o "$out/demo/cut" >/dev/null; cp danmu/rig.json "$out/demo/cut"; for d in bend alive; do cp "$out"/demo/cut/*.json "$out"/demo/cut/*.png "$out/demo/$d"; done; ./woora atlas examples/closet/rig.json -o "$out/demo/closet" >/dev/null; cp examples/closet/rig.json "$out/demo/closet"
./woora atlas examples/claude/rig.json -o "$out/demo/claude" >/dev/null; cp examples/claude/rig.json "$out/demo/claude"
# the .NET runtime is part of the build, so its licence goes with it
sdk=$(dirname "$(readlink -f "$(command -v dotnet)")"); cp "$sdk/LICENSE.txt" "$out/_framework/LICENSE.txt"; cp "$sdk/ThirdPartyNotices.txt" "$out/_framework/ThirdPartyNotices.txt"
find "$out/_framework" -name '*.br' -exec cat {} + | wc -c | awk '{ printf "runtime: %.2f MB with brotli\n", $1 / 1e6 }'
echo "$out"
