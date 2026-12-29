#!/bin/bash
# Runs the Unity player for real, which nothing else does before a release: makes prefabs of the examples with Make Prefab, draws them, and compares each picture with that of `woora view`.
#   builtin  the package alone, in the built-in pipeline: in the editor, in Play Mode and in a built player that runs in batch mode
#   urp      the same in the Universal Render Pipeline, with its usual renderer and with its 2D renderer, and with the VTuber module: a face comes in over UDP and the figure follows it
#   ios      the project of urp in the iOS Simulator, on an iPhone made for it and taken away afterwards. It is built with IL2CPP, as every build for a phone. Needs Xcode and Unity's iOS module
#   iphone   the same on a real iPhone that is paired with this Mac, unlocked and in developer mode. IPHONE names one of several (its UDID). It is signed with the team of Xcode, or that of IOS_TEAM, and a profile that is on this Mac already: nothing is registered with Apple. The app is taken off again
#   android  the project of urp as an APK, built with IL2CPP for ARM64, and run on the phone or emulator that adb finds. Without one it is only built, and the check says so. Needs Unity's Android module. ANDROID_SERIAL picks one of several phones
# On a phone and in a simulator it also measures the time of a frame with 1, 10 and 50 figures (Speed.cs). In a simulator these numbers say nothing about a phone.
# Say which to run: test.sh [builtin] [urp] [ios] [iphone] [android]. Without a name: builtin and urp. They run at the same time, each in a project of its own in .build/unity-check, where its logs and pictures are in out.
# Fails if a figure is not built or not drawn, if Unity logs an error or an exception, or if a picture differs.
# Needs Unity with a licence, and a screen's graphics (no -nographics). UNITY names the editor program if it is not the newest in Unity Hub.
# --no-build leaves out the players. The figures are those of `add` below; the check itself is Check.cs (editor), Run.cs (Play Mode, players), Urp.cs and Follow.cs.
set -e
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"; repo="$(cd "$here/../.." && pwd)"; all="$repo/.build/unity-check"
unity="${UNITY:-$(ls -d /Applications/Unity/Hub/Editor/*/Unity.app/Contents/MacOS/Unity "$HOME"/Unity/Hub/Editor/*/Editor/Unity 2>/dev/null | sort -V | tail -1)}"
[ -x "$unity" ] || { echo "no Unity found: install it with Unity Hub, or set UNITY to the editor program"; exit 1; }
version="$("$unity" -version | tail -1 | sed -E 's/^([0-9.]+[a-z][0-9]+).*/\1/')" # 2021.3 says more than that
build=1; kinds=(); for a in "$@"; do case "$a" in --no-build) build=0;; builtin|urp|ios|iphone|android) kinds+=("$a");; *) echo "unknown option $a"; exit 1;; esac; done
[ ${#kinds[@]} -gt 0 ] || kinds=(builtin urp)

# runs a program, and stops it after so many seconds: a Unity that waits for a licence or a dialog would wait for ever
limit() { local secs="$1"; shift; "$@" & local pid=$!; ( sleep "$secs"; kill $pid 2>/dev/null && echo "stopped after $secs s" ) 2>/dev/null & local dog=$!; local s=0; wait $pid || s=$?; pkill -P $dog sleep 2>/dev/null || true; wait $dog 2>/dev/null || true; return $s; }

# the figures: the rig and layers of each in rigs/<name>, and the picture of woora view in the pose that the check gives it
rm -rf "$all/figures"; mkdir -p "$all/figures/Rigs" "$all/figures/Want"
add() {
  local name="$1" from="$repo/$2" clip="$3" t="$4" to="$all/figures/Rigs/$1"; mkdir -p "$to"; cp "$from/rig.json" "$to/"; rsync -a --exclude '*.meta' "$from/layers/" "$to/layers/"
  "$repo/woora" view "$from/rig.json" --clip "$clip" --t "$t" -o "$all/figures/$name.png" >/dev/null; mv "$all/figures/$name.png" "$all/figures/Want/$name.bytes"; printf '%s\t%s\t%s\n' "$name" "$clip" "$t" >> "$all/figures/cases.txt"
}
add bear examples/bear flex 0.7
add robot examples/robot pick 0.8
add danmu danmu idle 1.3
add claude examples/claude walk 0.4
add snake examples/snake crawl 1.6
add closet examples/closet sway 0.7
add walker examples/walker step 0.5
cp "$repo/examples/claude/follow.json" "$all/figures/Rigs/claude/" # Follow.cs knows the controls of this one

project() { # project <kind>: a project with the figures and what this kind needs
  local made; made="$(sed -n 's/^m_EditorVersion: //p' "$proj/ProjectSettings/ProjectVersion.txt" 2>/dev/null)"; [ -z "$made" ] || [ "$made" = "$version" ] || rm -rf "$proj" # made by another Unity
  rm -rf "$out"; mkdir -p "$out" "$proj/Woora" "$proj/Assets/Editor" "$proj/Assets/Check" "$proj/Packages"; cp "$all/figures/cases.txt" "$out/"
  local f; for f in Rigs Want; do rsync -a --delete --exclude '*.meta' --exclude '*.prefab' --exclude 'atlas*' "$all/figures/$f/" "$proj/Assets/$f/"; done
  cp "$here/Check.cs" "$proj/Assets/Editor/"; cp "$here/Run.cs" "$here/Speed.cs" "$proj/Assets/Check/"
  rsync -a --delete "$repo/unity" "$repo/unity-vtuber" "$proj/Woora/" # copies: an older Unity writes the .meta files of a package anew
  local needs="\"com.woora.runtime\": \"file:$proj/Woora/unity\""
  if [ "$1" != builtin ]; then
    cp "$here/Urp.cs" "$here/Follow.cs" "$proj/Assets/Check/"; local own urp # the URP that comes with this Unity
    own="$(dirname "$unity")/.."; urp="$(sed -n 's/^ *"version": *"\(.*\)".*/\1/p' "$own"/{Resources,Data/Resources}/PackageManager/BuiltInPackages/com.unity.render-pipelines.universal/package.json 2>/dev/null | head -1)"
    [ -n "$urp" ] || { echo "this Unity has no Universal Render Pipeline"; return 1; }
    needs="$needs, \"com.woora.vtuber\": \"file:$proj/Woora/unity-vtuber\", \"com.unity.render-pipelines.universal\": \"$urp\""
  fi
  printf '{ "dependencies": { %s } }\n' "$needs" > "$proj/Packages/manifest.json"
  mkdir -p "$proj/ProjectSettings"; [ -f "$proj/ProjectSettings/ProjectVersion.txt" ] || echo "m_EditorVersion: $version" > "$proj/ProjectSettings/ProjectVersion.txt" # or Unity takes it for a project of long ago, and adds its packages for ads and purchases
}
editor() { # editor <log> <arguments>
  local log="$1"; shift; limit 1800 "$unity" -batchmode -projectPath "$proj" -logFile "$out/$log" "$@"
}
report() { cat "$1" 2>/dev/null || echo "no report: see $out"; } # what a check wrote

check() ( # check <kind>, in a shell of its own
  kind="$1"; proj="$all/$kind"; out="$proj/out"; project "$kind" || exit 1; status=0
  if [ "$kind" != builtin ] && [ ! -f "$proj/Assets/Check/URP.asset" ]; then
    editor setup.log -executeMethod WooraCheck.Urp.Setup || { echo "URP could not be set up: see $out/setup.log"; exit 1; }
  fi
  if [ "$kind" = ios ]; then phone; exit; fi
  if [ "$kind" = iphone ]; then phone device; exit; fi
  if [ "$kind" = android ]; then droid; exit; fi
  args=(-executeMethod WooraCheck.Check.Run -wooraOut "$out"); [ $build = 1 ] || args+=(-wooraNoBuild)
  editor editor.log "${args[@]}" || status=$?
  report "$out/report.txt"; [ $status = 0 ] && grep -qx PASSED "$out/report.txt" || { echo "the editor or Play Mode failed (exit $status)"; exit 1; }
  [ $build = 1 ] || exit 0
  player="$(ls "$out"/player/WooraCheck.app/Contents/MacOS/* "$out"/player/WooraCheck.exe "$out"/player/WooraCheck 2>/dev/null | head -1)"; [ -n "$player" ] || { echo "no player was built"; exit 1; }
  limit 300 "$player" -batchmode -logFile "$out/player.log" -wooraReport "$out/player.txt" >/dev/null || status=$?
  report "$out/player.txt"; [ $status = 0 ] && grep -q "player: PASSED" "$out/player.txt" || { echo "the player failed (exit $status)"; exit 1; }
)

phone() {
  export DEVELOPER_DIR="${DEVELOPER_DIR:-$(ls -d /Applications/Xcode*.app/Contents/Developer 2>/dev/null | sort -V | tail -1)}"; [ -n "$DEVELOPER_DIR" ] || { echo "no Xcode found"; exit 1; } # the one that xcode-select names may be the command line tools alone
  id=""; local real="${1:-}" sdk=iphonesimulator to='generic/platform=iOS Simulator' sign=(CODE_SIGNING_ALLOWED=NO) flags=()
  if [ -n "$real" ]; then # look for the phone first: the build takes minutes
    xcrun devicectl list devices --json-output "$out/devices.json" >/dev/null 2>&1 || true; id="${IPHONE:-$(python3 -c 'import json, sys
for d in json.load(open(sys.argv[1]))["result"]["devices"]:
    h = d["hardwareProperties"]
    if h.get("platform") == "iOS" and h.get("reality") == "physical" and d["connectionProperties"].get("pairingState") == "paired" and d["connectionProperties"].get("tunnelState") != "unavailable": print(h["udid"]); break' "$out/devices.json" 2>/dev/null)}"; rm -f "$out/devices.json"
    [ -n "$id" ] || { echo "no iPhone is connected"; exit 1; }
    local team="${IOS_TEAM:-$(defaults read com.apple.dt.Xcode IDEProvisioningTeamByIdentifier 2>/dev/null | sed -n 's/^ *teamID = \(.*\);/\1/p' | head -1)}"; [ -n "$team" ] || { echo "Xcode has no team to sign with: set IOS_TEAM"; exit 1; }
    ! xcrun devicectl device info apps --device "$id" --bundle-id com.woora.check 2>/dev/null | grep -q com.woora.check || { echo "com.woora.check is on that phone already: take it off first"; exit 1; }
    sdk=iphoneos; to='generic/platform=iOS'; sign=(DEVELOPMENT_TEAM="$team" CODE_SIGN_STYLE=Automatic); flags=(-wooraDevice)
  fi
  editor editor.log -buildTarget iOS -executeMethod WooraCheck.Check.Run -wooraPhone ${flags[@]+"${flags[@]}"} -wooraOut "$out" || status=$?
  report "$out/report.txt"; [ $status = 0 ] && grep -qx PASSED "$out/report.txt" || { echo "the build for iOS failed (exit $status)"; exit 1; }
  xcodebuild -project "$out/xcode/Unity-iPhone.xcodeproj" -scheme Unity-iPhone -configuration Release -sdk "$sdk" -destination "$to" -derivedDataPath "$proj/xcode-made" "${sign[@]}" build > "$out/xcode.log" 2>&1 || { grep -m5 'error:' "$out/xcode.log"; echo "Xcode failed: see $out/xcode.log"; exit 1; }
  app="$(ls -d "$proj"/xcode-made/Build/Products/Release-$sdk/*.app | head -1)"
  if ! plutil -extract UIApplicationSceneManifest raw "$app/Info.plist" >/dev/null 2>&1; then # iOS 27 stops an app at its start that was built with its SDK and has no scenes, and Unity 6000.2 makes such apps. Say that this one was built with the SDK before
    main="$app/$(plutil -extract CFBundleExecutable raw "$app/Info.plist")"; local as=iossim who=-; [ -z "$real" ] || { as=ios; who="$(codesign -d --extract-certificates="$out/cert" "$app" 2>/dev/null; shasum "$out/cert0" | cut -c1-40)"; rm -f "$out"/cert?; }
    xcrun vtool -set-build-version $as 15.0 26.0 -replace -output "$main.new" "$main" 2>/dev/null; mv "$main.new" "$main"; chmod +x "$main"; codesign -f -s "$who" --preserve-metadata=entitlements "$app" 2>/dev/null || { echo "the app could not be signed again"; exit 1; }
  fi
  if [ -n "$real" ]; then on_iphone; exit; fi
  local type runtime; read -r type runtime < <(xcrun simctl list runtimes -j | python3 -c 'import json, sys
all = [(r, [t["identifier"] for t in r["supportedDeviceTypes"] if t["productFamily"] == "iPhone"]) for r in json.load(sys.stdin)["runtimes"] if r["isAvailable"] and r["platform"] == "iOS"]
if all: r, t = max(all, key=lambda x: len(x[1])); print(t[-1], r["identifier"])') || true # a system may be there for a single model: the one for the most
  [ -n "$runtime" ] || { echo "Xcode has no iOS Simulator: add one in its settings"; exit 1; }
  id="$(xcrun simctl create woora-check "$type" "$runtime")"; trap 'xcrun simctl delete "$id" >/dev/null 2>&1' EXIT # only the one made here
  xcrun simctl bootstatus "$id" -b >/dev/null; xcrun simctl install "$id" "$app"; data="$(xcrun simctl get_app_container "$id" com.woora.check data)/Documents"
  pid="$(xcrun simctl launch --stdout="$out/player.log" --stderr="$out/player-errors.log" "$id" com.woora.check | sed 's/.*: //')"
  for ((i = 0; i < 300; i++)); do grep -qE '^ios: (PASSED|FAILED)$' "$data/player.txt" 2>/dev/null && break; kill -0 "$pid" 2>/dev/null || { echo "the app is gone: see Console, Crash Reports"; break; }; sleep 1; done
  cp -R "$data/player.txt" "$data/got" "$out/" 2>/dev/null || true; report "$out/player.txt"; grep -qx "ios: PASSED" "$out/player.txt" 2>/dev/null || { echo "the app in the simulator failed, or did not finish in 300 s"; exit 1; }
}

on_iphone() { # with $id, $app and $out of phone
  trap 'xcrun devicectl device uninstall app --device "$id" com.woora.check >/dev/null 2>&1' EXIT
  xcrun devicectl device install app --device "$id" "$app" > "$out/install.log" 2>&1 || { tail -5 "$out/install.log"; echo "the iPhone did not take the app"; exit 1; }
  xcrun devicectl device process launch --device "$id" com.woora.check > "$out/launch.log" 2>&1 || { tail -5 "$out/launch.log"; echo "the app did not start: is the iPhone unlocked?"; exit 1; }
  from() { xcrun devicectl device copy from --device "$id" --domain-type appDataContainer --domain-identifier com.woora.check --source "Documents/$1" --destination "$out/$1" >/dev/null 2>&1; }
  for ((i = 0; i < 60; i++)); do sleep 4; from player.txt && grep -qE '^ios: (PASSED|FAILED)$' "$out/player.txt" && break; done; from got || true
  report "$out/player.txt"; grep -qx "ios: PASSED" "$out/player.txt" 2>/dev/null || { echo "the app on the iPhone failed, or did not finish in time"; exit 1; }
}

droid() {
  editor editor.log -buildTarget Android -executeMethod WooraCheck.Check.Run -wooraPhone -wooraOut "$out" || status=$?
  report "$out/report.txt"; [ $status = 0 ] && grep -qx PASSED "$out/report.txt" || { echo "the build for Android failed (exit $status)"; exit 1; }
  local own; own="$(cd "$(dirname "$unity")/.." && pwd)"; adb="$(ls "$own"/../../PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb "$own"/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb 2>/dev/null | head -1)"; adb="${ADB:-${adb:-adb}}"
  app=com.woora.check; put=0; ours=1; ! pgrep -f 'adb .*fork-server' >/dev/null || ours=0
  trap '[ $put = 0 ] || "$adb" uninstall "$app" >/dev/null 2>&1; [ $ours = 0 ] || "$adb" kill-server >/dev/null 2>&1' EXIT # the app goes, and the server of adb if it was started here
  export ANDROID_SERIAL="${ANDROID_SERIAL:-$("$adb" devices 2>/dev/null | awk '$2 == "device" { print $1; exit }')}"; [ -n "$ANDROID_SERIAL" ] || { echo "android: built, NOT RUN: adb finds no phone and no emulator"; exit 0; }
  local data="/sdcard/Android/data/$app/files"; "$adb" shell pm list packages "$app" | grep -q . && { echo "$app is on that phone already: take it off first"; exit 1; }
  put=1; "$adb" install "$out/check.apk" >/dev/null || { echo "the phone did not take the app"; exit 1; }
  "$adb" shell monkey -p "$app" -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1; sleep 3
  for ((i = 0; i < 300; i++)); do "$adb" shell cat "$data/player.txt" 2>/dev/null | tr -d '\r' | grep -qE '^android: (PASSED|FAILED)$' && break; "$adb" shell pidof "$app" >/dev/null || { echo "the app is gone: see $out/player.log"; break; }; sleep 1; done
  "$adb" logcat -d -s Unity AndroidRuntime > "$out/player.log" 2>/dev/null || true; "$adb" pull "$data/player.txt" "$out/" >/dev/null 2>&1 || true; "$adb" pull "$data/got" "$out/" >/dev/null 2>&1 || true
  report "$out/player.txt"; grep -qx "android: PASSED" "$out/player.txt" 2>/dev/null || { echo "the app on the phone failed, or did not finish in 300 s"; exit 1; }
}

echo "Unity: $unity"; echo "at the same time: ${kinds[*]} (logs and pictures: $all/<name>/out) ..."
pids=(); for k in "${kinds[@]}"; do check "$k" > "$all/$k.txt" 2>&1 & pids+=($!); done
bad=(); for i in "${!kinds[@]}"; do s=0; wait "${pids[$i]}" || s=$?; echo "== ${kinds[$i]}"; cat "$all/${kinds[$i]}.txt"; [ $s = 0 ] || bad+=("${kinds[$i]}"); done
[ ${#bad[@]} = 0 ] || { echo "failed: ${bad[*]}"; exit 1; }
for k in "${kinds[@]}"; do grep -h "NOT RUN" "$all/$k.txt" || true; done; echo "all good"
