#!/bin/sh
# Builds the browser runtime and the demo into .build/web-site. Needs the .NET 10 SDK with `dotnet workload install wasm-tools`.
# The code is interpreted: 0.9 MB to download. --fast compiles it ahead of time: 1.8 MB, and a frame costs a third.
set -e
cd "$(dirname "$0")/.."; aot=false; out=.build/web-site; [ "$1" = --fast ] && aot=true && out=.build/web-fast
PATH="$HOME/.dotnet:$PATH"; export PATH
rm -rf "$out" .build/web-publish; dotnet publish web/woora-web.csproj -c Release -p:Aot=$aot -o .build/web-publish -v quiet -nologo
mkdir -p "$out/demo/claude"; cp -R .build/web-publish/wwwroot/_framework web/woora.js "$out"; cp web/demo/*.html web/demo/*.js "$out/demo"
cp -R web/demo/jelly "$out/demo"
./woora atlas examples/claude/rig.json -o "$out/demo/claude" >/dev/null; cp examples/claude/rig.json "$out/demo/claude"
find "$out/_framework" -name '*.br' -exec cat {} + | wc -c | awk '{ printf "runtime: %.2f MB with brotli\n", $1 / 1e6 }'
echo "$out"
