#!/bin/bash
# The version of woora stands in a dozen files: packages, install lines in the documents and pages, examples of a tag in the workflows.
#   .github/version.sh           says which version this is
#   .github/version.sh 0.7.0     writes that version everywhere, and lists other places that still name the old one, for you to look at
#   .github/version.sh --check   fails if the places do not agree. With a version after it, also if that is not the one
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
num='[0-9]+\.[0-9]+\.[0-9]+'
now="$(sed -nE "s/^  \"version\": \"($num)\".*/\1/p" unity/package.json)"; [ -n "$now" ] || { echo "no version in unity/package.json"; exit 1; }
packages=(unity/package.json unity-vtuber/package.json .claude-plugin/plugin.json)
# file:line:version of every place that has to name the current version
places() {
  grep -HnoE "^  \"version\": \"$num\"" "${packages[@]}"; grep -HnoE "^version = \"$num\"" pyproject.toml
  git grep -noE "woora\.git\?path=/unity(-vtuber)?#v$num"; git grep -noE "such as v$num" -- .github/workflows
}
case "${1:-}" in
  '') echo "$now" ;;
  --check)
    want="${2:-$now}"; bad="$(places | grep -vE "[^0-9.]${want//./\\.}\"?$" || true)"
    for f in "${packages[@]}"; do grep -qE "^  \"version\": \"$num\"" "$f" || bad+="${bad:+$'\n'}$f: no version found"; done
    grep -qE "^version = \"$num\"" pyproject.toml || bad+="${bad:+$'\n'}pyproject.toml: no version found"
    if [ -n "$bad" ]; then echo "these do not name $want:"; echo "$bad"; exit 1; fi; echo "$want in $(places | wc -l | tr -d ' ') places" ;;
  *)
    new="${1#v}"; [[ "$new" =~ ^$num$ ]] || { echo "not a version: $1 (write it as 0.7.0)"; exit 2; }
    places | cut -d: -f1 | sort -u | while IFS= read -r f; do
      sed -E -i.bak -e "s/^(  \"version\": \")$num\"/\1$new\"/" -e "s/^(version = \")$num\"/\1$new\"/" -e "s/(woora\.git\?path=\/unity(-vtuber)?#v)$num/\1$new/g" -e "s/(such as v)$num/\1$new/g" "$f"; rm "$f.bak"; echo "$f"
    done
    "$0" --check "$new"
    left="$(git grep -nF "$now" -- ':!*.svg' | cut -c1-160 || true)"; if [ "$new" != "$now" ] && [ -n "$left" ]; then echo "still naming $now, look whether that is right:"; echo "$left"; fi ;;
esac
