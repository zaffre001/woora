#!/bin/sh
# Builds the demo and puts it on GitHub Pages: the branch gh-pages of `origin`, always one commit, so that old builds do not pile up.
# --dry leaves the pages in .build/pages and pushes nothing.
set -e
cd "$(dirname "$0")/.."; PATH="$HOME/.dotnet:$PATH"; export PATH
if [ "$1" != --dry ] && [ -n "$(git status --porcelain)" ]; then echo "commit first: the pages name the commit they were built from" >&2; exit 1; fi
from=$(git rev-parse --short HEAD); sh web/build.sh
out=.build/pages; rm -rf "$out"; cp -R .build/web-site "$out"
find "$out" \( -name '*.br' -o -name '*.gz' \) -delete                    # GitHub compresses by itself
touch "$out/.nojekyll"                                                    # or it would leave out _framework
echo '<!DOCTYPE html><html lang="en"><meta charset="utf-8"><title>woora</title><meta http-equiv="refresh" content="0; url=demo/"><a href="demo/">woora in the browser</a></html>' > "$out/index.html"
cp LICENSE LICENSE-ART.md "$out"
# the .NET runtime is part of the pages, so its licence goes with it
sdk=$(dirname "$(readlink -f "$(command -v dotnet)")"); cp "$sdk/LICENSE.txt" "$out/_framework/LICENSE.txt"; cp "$sdk/ThirdPartyNotices.txt" "$out/_framework/ThirdPartyNotices.txt"
du -sh "$out"
[ "$1" = --dry ] && exit 0
# a repository of its own inside .build, so that this one's index and branches are not touched
url=$(git remote get-url origin); name=$(git config user.name); mail=$(git config user.email)
git -C "$out" init -q -b gh-pages; git -C "$out" add -A
git -C "$out" -c user.name="$name" -c user.email="$mail" commit -q -m "The web demo, built from $from"
git -C "$out" push -q --force "$url" gh-pages; rm -rf "$out/.git"; echo "pushed, built from $from"
