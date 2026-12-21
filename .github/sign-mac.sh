#!/bin/bash
# Signs programs and libraries for macOS with a Developer ID and has Apple notarize them, so that a Mac opens them after a download with a browser:
#   .github/sign-mac.sh out/woora [more files]
# Reads these from the environment (secrets of the repository). With none of them set it says so and leaves the files as they are; with only some, it fails.
#   MACOS_CERTIFICATE            the certificate "Developer ID Application" with its private key, a .p12 file in base64
#   MACOS_CERTIFICATE_PASSWORD   the password of that .p12
#   NOTARY_KEY                   an App Store Connect API key, the text of its .p8 file
#   NOTARY_KEY_ID NOTARY_ISSUER  the ID of that key, and the issuer ID above the list of keys
# A program or library by itself cannot carry Apple's ticket (stapler takes only bundles, disk images and packages), so a Mac asks Apple for it the first time and needs the network then.
set -euo pipefail
names=(MACOS_CERTIFICATE MACOS_CERTIFICATE_PASSWORD NOTARY_KEY NOTARY_KEY_ID NOTARY_ISSUER); missing=()
for n in "${names[@]}"; do [ -n "${!n:-}" ] || missing+=("$n"); done
if [ ${#missing[@]} = ${#names[@]} ]; then echo "::warning::not signed for macOS: the repository has none of the secrets ${names[*]}"; exit 0; fi
[ ${#missing[@]} = 0 ] || { echo "::error::cannot sign for macOS, these secrets are missing: ${missing[*]}"; exit 1; }
[ $# -gt 0 ] || { echo "name the files to sign"; exit 2; }

# a keychain of its own, which goes away at the end, and so do the two files with keys
tmp="$(mktemp -d)"; chain="$tmp/sign.keychain-db"; pass="$(openssl rand -hex 24)"; was=()
while IFS= read -r k; do was+=("$k"); done < <(security list-keychains -d user | sed -e 's/^ *"//' -e 's/"$//')
clean() { security list-keychains -d user -s ${was[@]+"${was[@]}"} || true; security delete-keychain "$chain" 2>/dev/null || true; rm -rf "$tmp"; }
trap clean EXIT; umask 077
printf %s "$MACOS_CERTIFICATE" | base64 --decode > "$tmp/cert.p12"; printf '%s\n' "$NOTARY_KEY" > "$tmp/key.p8"
security create-keychain -p "$pass" "$chain"; security set-keychain-settings -lut 3600 "$chain"; security unlock-keychain -p "$pass" "$chain"
security import "$tmp/cert.p12" -k "$chain" -P "$MACOS_CERTIFICATE_PASSWORD" -T /usr/bin/codesign >/dev/null
security set-key-partition-list -S apple-tool:,apple: -s -k "$pass" "$chain" >/dev/null; security list-keychains -d user -s "$chain" ${was[@]+"${was[@]}"}
who="$(security find-identity -v -p codesigning "$chain" | awk '/"Developer ID Application:/ { print $2; exit }')"
[ -n "$who" ] || { echo "::error::MACOS_CERTIFICATE holds no valid \"Developer ID Application\" certificate with its key. A certificate for development or for the App Store does not do"; exit 1; }

for f in "$@"; do codesign --force --timestamp --options runtime --sign "$who" --keychain "$chain" "$f"; codesign --verify --strict --verbose=2 "$f"; done
i=0; mkdir "$tmp/send"; for f in "$@"; do i=$((i + 1)); mkdir "$tmp/send/$i"; cp "$f" "$tmp/send/$i/"; done
ditto -c -k "$tmp/send" "$tmp/send.zip"; login=(--key "$tmp/key.p8" --key-id "$NOTARY_KEY_ID" --issuer "$NOTARY_ISSUER")
xcrun notarytool submit "$tmp/send.zip" "${login[@]}" --wait --timeout 30m --output-format json > "$tmp/told.json" || true
field() { plutil -extract "$1" raw -o - "$tmp/told.json" 2>/dev/null || true; }
if [ "$(field status)" != Accepted ]; then
  echo "::error::Apple did not notarize the files"; cat "$tmp/told.json"; id="$(field id)"; [ -z "$id" ] || xcrun notarytool log "$id" "${login[@]}" || true; exit 1
fi
echo "signed and notarized: $*"
