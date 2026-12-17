#!/bin/bash
# Builds the Godot extension for this computer into godot/addons/woora/bin. Needs the .NET 10 SDK and a C toolchain
# (Xcode's command line tools, clang, or Visual Studio with C++). The first time, dotnet downloads Microsoft's ahead-of-time compiler from NuGet.
# An argument names another target of the same system, such as osx-x64. --vtuber builds the library that also follows a face and a voice (see unity-vtuber/). It replaces the library of the same folder, so build again without it to go back. The two arguments come in any order.
set -e
cd "$(dirname "${BASH_SOURCE[0]}")"; PATH="$PATH:$HOME/.dotnet"
rid=""; kind=plain; props=()
for a in "$@"; do case "$a" in --vtuber) kind=vtuber; props=(-p:Vtuber=true);; *) rid="$a";; esac; done
if [ -z "$rid" ]; then
  case "$(uname -s)" in Darwin) os=osx;; Linux) os=linux;; *) os=win;; esac
  case "$(uname -m)" in arm64|aarch64) rid=$os-arm64;; *) rid=$os-x64;; esac
fi
out="../.build/godot/$kind/$rid"; to="addons/woora/bin/$rid"
dotnet publish src/woora-godot.csproj -c Release -r "$rid" -o "$out" "${props[@]}" -v quiet -nologo
mkdir -p "$to"
echo "built the $kind library for $rid:"
for f in woora.dylib woora.dll woora.so; do if [ -f "$out/$f" ]; then cp "$out/$f" "$to/$f.new"; mv -f "$to/$f.new" "$to/$f"; echo "godot/$to/$f ($kind)"; fi; done # moved: Godot may have the old one open
