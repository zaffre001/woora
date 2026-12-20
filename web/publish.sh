#!/bin/sh
# Builds the demo, adds the front page and llms.txt, and puts them on GitHub Pages: the branch gh-pages of `origin`, always one commit, so that old builds do not pile up.
# --dry leaves the pages in .build/pages and pushes nothing.
set -e
cd "$(dirname "$0")/.."; PATH="$HOME/.dotnet:$PATH"; export PATH
if [ "$1" != --dry ] && [ -n "$(git status --porcelain)" ]; then echo "commit first: the pages name the commit they were built from" >&2; exit 1; fi
from=$(git rev-parse --short HEAD); sh web/build.sh --vtuber
out=.build/pages; rm -rf "$out"; cp -R .build/web-site "$out"
find "$out" \( -name '*.br' -o -name '*.gz' \) -delete                    # GitHub compresses by itself
touch "$out/.nojekyll"                                                    # or it would leave out _framework
cp -R web/site/* llms.txt "$out"; mkdir "$out/img"; cp docs/danmu-bones.png docs/walker.gif docs/ask.mp4 docs/og/*.png "$out/img"   # the front page and the Korean and Japanese pages in ko/ and ja/, for people and search engines, the recording of woora ask, and the pictures of shared links (docs/og/make.js)
{ cat llms.txt; for f in skills/woora/SKILL.md skills/woora/vtuber.md SPEC.md; do printf '\n---\n\nFile: %s\n\n' "$f"; cat "$f"; done; } > "$out/llms-full.txt"   # all an agent needs in one file
cp LICENSE LICENSE-ART.md "$out"
# the .NET runtime is part of the pages, so its licence goes with it
sdk=$(dirname "$(readlink -f "$(command -v dotnet)")"); cp "$sdk/LICENSE.txt" "$out/_framework/LICENSE.txt"; cp "$sdk/ThirdPartyNotices.txt" "$out/_framework/ThirdPartyNotices.txt"
du -sh "$out"
[ "$1" = --dry ] && exit 0
# a repository of its own inside .build, so that this one's index and branches are not touched
url=$(git remote get-url origin); name=$(git config user.name); mail=$(git config user.email)
git -C "$out" init -q -b gh-pages; git -C "$out" add -A
git -C "$out" -c user.name="$name" -c user.email="$mail" commit -q -m "The web pages, built from $from"
git -C "$out" push -q --force "$url" gh-pages; rm -rf "$out/.git"; echo "pushed, built from $from"
