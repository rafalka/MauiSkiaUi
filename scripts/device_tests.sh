#!/usr/bin/env bash
#
# Run the on-device tests (tests/MauiSkiaUi.DeviceTests: a render check, the hosted-control, surface-state, password reveal, input connection, keyboard place, screen reader state, shared-services and GPU surface release checks and memory leak
# scenarios with real handlers and platform views) and report the results. Builds the app (Release by default), installs it, launches it with --autorun --exit,
# collects its "SKUILEAK" console lines and exits non-zero when anything failed.
# Results: artifacts/device-tests/<timestamp>/{<target>.log,build.log} (Android: also logcat.log, the device's whole log).
#
#   scripts/device_tests.sh -t maccatalyst
#   scripts/device_tests.sh -t android                         # the only adb device
#   scripts/device_tests.sh -t android -s 2299011508047ece -S ButtonsClicked,NativeOverlays
#   scripts/device_tests.sh -t ios                             # the booted simulator
#   scripts/device_tests.sh -t ios -s <device-udid>            # physical device (devicectl, or mlaunch below iOS 17)
#   scripts/device_tests.sh -t ios -s <udid> --xcode /Applications/Xcode-26.6.0.app   # below iOS 17 with an Xcode that still mounts its developer image
#   scripts/device_tests.sh -t maccatalyst --aot               # Native AOT (fully trimmed) build of the app
#   scripts/device_tests.sh -t maccatalyst --net 10            # the .NET 10 line (Mono, MAUI 10); default: net11 (CoreCLR, MAUI 11)
#   scripts/device_tests.sh -t android --trim                  # fully trimmed build (no AOT)
#   scripts/device_tests.sh -t maccatalyst -S NativeOverlays --placement-tolerance -1   # the hosted check must fail
#
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
APP_DIR="$REPO_ROOT/tests/MauiSkiaUi.DeviceTests"
PROJECT="$APP_DIR/MauiSkiaUi.DeviceTests.csproj"
APP_ID="com.rkdevel.skiauidevicetests"
ACTIVITY="$APP_ID/skiauidevicetests.MainActivity"
PREFIX="SKUILEAK"

TARGET=""
DEVICE=""
CONFIG="Release"
SCENARIOS=""
OUT=""
TIMEOUT=900
BUILD=true
AOT=false
TRIM=false
PLACEMENT_TOLERANCE=""
XCODE=""
NET="${SKUI_NET:-}"

usage() {
    cat <<'EOF'
Usage: scripts/device_tests.sh -t TARGET [options]

  -t TARGET        android | ios | maccatalyst
  -s DEVICE        adb serial (android) or simulator / device UDID (ios); default: the only connected one / booted simulator
  -c CONFIG        Release (default) or Debug. Debug may keep instances alive (debugger, Hot Reload)
  -S LIST          comma separated scenario names (default: all)
  -o DIR           output directory (default artifacts/device-tests/<timestamp>)
  --net 10|11      .NET line (default: SKUI_NET, else net11; SDK 10 builds net10 only). net10 iOS / Mac Catalyst
                   apps build with SDK 10: dotnet then runs from net10, whose global.json selects it
  --timeout SEC    give up after SEC seconds (default 900)
  --aot            publish the app with Native AOT (implies full trimming); fails on trim / AOT warnings from SkiaUi
  --trim           build the app fully trimmed (TrimMode=full, no AOT); fails on trim warnings from SkiaUi
  --placement-tolerance DIPS
                   override the hosted-control check's tolerance (default 1.01; a negative value must make it fail)
  --xcode PATH     Xcode (.app or its Developer folder) mlaunch uses below iOS 17: newer Xcodes may fail to mount the
                   device's developer image (HE0032)
  --no-build       reuse the last build
  -h, --help       this help
EOF
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        -t) TARGET="$2"; shift 2 ;;
        -s) DEVICE="$2"; shift 2 ;;
        -c) CONFIG="$2"; shift 2 ;;
        -S) SCENARIOS="$2"; shift 2 ;;
        -o) OUT="$2"; shift 2 ;;
        --timeout) TIMEOUT="$2"; shift 2 ;;
        --no-build) BUILD=false; shift ;;
        --xcode) XCODE="$2"; shift 2 ;;
        --net) NET="$2"; shift 2 ;;
        --aot) AOT=true; shift ;;
        --trim) TRIM=true; shift ;;
        --placement-tolerance) PLACEMENT_TOLERANCE="$2"; shift 2 ;;
        -h|--help) usage; exit 0 ;;
        *) echo "unknown option $1" >&2; usage; exit 2 ;;
    esac
done
[[ "$TARGET" =~ ^(android|ios|maccatalyst)$ ]] || { usage; exit 2; }
[[ -z "$NET" || "$NET" =~ ^1[01]$ ]] || { echo "--net takes 10 or 11" >&2; exit 2; }

OUT="${OUT:-$REPO_ROOT/artifacts/device-tests/$(date +%Y%m%d-%H%M%S)}"
mkdir -p "$OUT"
OUT="$(cd "$OUT" && pwd)" # absolute: dotnet may run from net10 below

# net10 iOS / Mac Catalyst apps only build with SDK 10's workload (Directory.Build.props): select it through net10.
if [[ "$NET" == 10 && "$TARGET" != android && "$(dotnet --version)" != 10.* ]]; then
    cd "$REPO_ROOT/net10"
    [[ "$(dotnet --version)" == 10.* ]] || { echo "net10 $TARGET apps need a .NET SDK 10.0.4xx with its iOS / Mac Catalyst workloads" >&2; exit 1; }
fi
LOG="$OUT/$TARGET.log"
log() { echo "[device-tests] $*" >&2; }
# macOS without coreutils has no `timeout`; run unbounded there.
command -v timeout >/dev/null || timeout() { shift; "$@"; }

# ---- devices -------------------------------------------------------------------------------------------------------

ios_is_simulator() { xcrun simctl list devices | grep -q "$DEVICE"; }

case "$TARGET" in
    android)
        if [[ -z "$DEVICE" ]]; then
            DEVICE="$(adb devices | awk 'NR>1 && $2=="device" {print $1}' | head -1)"
            [[ -n "$DEVICE" ]] || { echo "no adb device" >&2; exit 1; }
        fi ;;
    ios)
        if [[ -z "$DEVICE" ]]; then
            DEVICE="$(xcrun simctl list devices booted | grep -Eo '[0-9A-F-]{36}' | head -1)"
            [[ -n "$DEVICE" ]] || { echo "no booted simulator; pass -s UDID" >&2; exit 1; }
        fi ;;
esac

# The project lists net11 first, so without --net the newest line this SDK builds wins.
TFM="$(dotnet msbuild "$PROJECT" -getProperty:TargetFrameworks | tr ';' '\n' | grep -- "^net${NET:-[0-9]*}\.0-$TARGET\$" | head -1)"
[[ -n "$TFM" ]] || { echo "no ${NET:+net$NET }$TARGET target framework in $PROJECT" >&2; exit 1; }
RID=""
HOST_ARCH="$(uname -m | sed 's/x86_64/x64/')"
if [[ "$TARGET" == ios ]]; then RID=ios-arm64; ios_is_simulator && RID="iossimulator-$HOST_ARCH"; fi
if [[ "$TARGET" == android ]]; then
    # Only the device's ABI (an x86_64 emulator on CI, arm64 phones): a quarter of the all-ABI build; Native AOT needs one anyway.
    case "$(adb -s "$DEVICE" shell getprop ro.product.cpu.abi | tr -d '\r')" in
        x86_64) RID=android-x64 ;;
        x86) RID=android-x86 ;;
        armeabi-v7a) RID=android-arm ;;
        *) RID=android-arm64 ;;
    esac
fi
if [[ "$AOT" == true && "$TARGET" == maccatalyst ]]; then
    RID="maccatalyst-$HOST_ARCH" # Native AOT compiles one runtime identifier.
fi
IOS_MLAUNCH=false
if [[ "$TARGET" == ios && "$RID" == ios-arm64 ]] && ! xcrun devicectl list devices 2>/dev/null | grep -q "$DEVICE"; then
    IOS_MLAUNCH=true # devicectl knows only iOS 17+ devices; older ones install and launch through mlaunch
fi
if [[ "$IOS_MLAUNCH" == true && ( "$AOT" == true || "$TRIM" == true ) ]]; then
    echo "--aot / --trim are not supported for iOS devices below iOS 17 (mlaunch path); use a simulator or an iOS 17+ device" >&2
    exit 2
fi

# ---- build ---------------------------------------------------------------------------------------------------------

skiaui_warnings() { # build log → trim / AOT warnings attributed to SkiaUi (source path, assembly, package or namespace)
    python3 - "$1" "$REPO_ROOT" <<'PY'
import re, sys
log, root = sys.argv[1], sys.argv[2]
# Library sources: this checkout's MauiSkiaUi/ folder, or /_/MauiSkiaUi/ in deterministic (CI) builds.
skiaui = re.compile(
    "(?:" + re.escape(root) + "|/_)/MauiSkiaUi/"
    r"|Assembly 'MauiSkiaUi'|MauiSkiaUi\.dll|SkiaUi\.Maui"
    r"|(?<![\w.])MauiSkiaUi\.(?!DeviceTests|LeakTests)[A-Z]")  # library types, not the test app's own namespaces
project_context = re.compile(r"\s\[[^\]]*\]\s*$")  # MSBuild's trailing "[<project>::TargetFramework=…]"
seen = set()
for line in open(log, errors="replace"):
    if re.search(r"warning IL\d{4}", line) and skiaui.search(project_context.sub("", line)) and line not in seen:
        seen.add(line)
        print(line.rstrip())
PY
}

build() {
    log "building $CONFIG $TFM${RID:+ ($RID)}"
    rm -rf "$APP_DIR/bin/$CONFIG/$TFM"
    # Incremental iOS (AOT) builds after a library change can crash at launch ("Failed to load AOT module").
    [[ "$TARGET" == ios ]] && rm -rf "$APP_DIR/obj/$CONFIG/$TFM"
    # Only this target framework (also for the library): restore then needs no other platform's workload.
    local args=(-c "$CONFIG" -f "$TFM" "-p:TargetFrameworks=$TFM" "$PROJECT" -v q -nologo)
    [[ -n "$RID" ]] && args+=(-p:RuntimeIdentifier=$RID)
    local command=build
    if [[ "$AOT" == true ]]; then
        args+=(-p:PublishAot=true)
        if [[ "$RID" == iossimulator-* ]]; then
            args+=(-p:_IsPublishing=true) # the iOS SDK refuses `publish` for simulators; a publishing build still compiles AOT
        else
            command=publish
        fi
    fi
    [[ "$TRIM" == true ]] && args+=(-p:TrimMode=full)
    # Each trim warning on its own line (not one per assembly), so the SkiaUi check below sees them.
    [[ "$AOT" == true || "$TRIM" == true ]] && args+=(-p:TrimmerSingleWarn=false)
    [[ "$TARGET" == android && "$AOT" != true ]] && args+=(-t:SignAndroidPackage)
    dotnet "$command" "${args[@]}" >"$OUT/build.log" 2>&1 || { tail -30 "$OUT/build.log" >&2; echo "build failed ($OUT/build.log)" >&2; exit 1; }
    if [[ "$AOT" == true || "$TRIM" == true ]]; then
        # Trim / AOT warnings the app build reports for SkiaUi code: apps using SkiaUi would see the same.
        local warnings
        warnings="$(skiaui_warnings "$OUT/build.log")"
        if [[ -n "$warnings" ]]; then
            echo "$warnings" >&2
            echo "trim / AOT warnings from SkiaUi ($OUT/build.log)" >&2
            exit 1
        fi
        log "no trim / AOT warnings from SkiaUi"
    fi
}

output() { # glob below bin/<config>/<tfm> (or its <rid> folder, where a publish puts it)
    local match
    # shellcheck disable=SC2086
    # Top level first, in its own ls: one ls sorts both globs together by locale, which can put a RID folder's match first.
    match="$({ ls -d "$APP_DIR"/bin/$CONFIG/$TFM/$1 2>/dev/null; ls -d "$APP_DIR"/bin/$CONFIG/$TFM/*/$1 2>/dev/null; } | head -1)"
    [[ -n "$match" ]] || { echo "build output $1 not found under $APP_DIR/bin/$CONFIG/$TFM" >&2; exit 1; }
    echo "$match"
}

# ---- run -----------------------------------------------------------------------------------------------------------

app_args=(--autorun --exit)
[[ -n "$SCENARIOS" ]] && app_args+=(--scenarios "$SCENARIOS")
[[ -n "$PLACEMENT_TOLERANCE" ]] && app_args+=(--placement-tolerance "$PLACEMENT_TOLERANCE")

filter() { grep "$PREFIX" | sed "s/.*$PREFIX/$PREFIX/"; }

# A system dialog ("… isn't responding", "… keeps stopping": common for the launcher or System UI on a slow emulator) keeps the
# window focus, and Android connects the keyboard only to the focused window: every text input check under one fails. On an
# emulator, no new ones show while the tests run (the setting is put back afterwards), and those that show are closed. Either way
# Android ends an app that hangs instead of asking, the test app included, so a phone is left alone: the focus check names the dialog.
hide_system_dialogs() {
    [[ "$(adb -s "$DEVICE" shell getprop ro.boot.qemu | tr -d '\r')" == 1 ]] || return 0
    HIDE_ERROR_DIALOGS="$(adb -s "$DEVICE" shell settings get global hide_error_dialogs | tr -d '\r')"
    trap restore_system_dialogs EXIT
    adb -s "$DEVICE" shell settings put global hide_error_dialogs 1
    adb -s "$DEVICE" shell am broadcast -a android.intent.action.CLOSE_SYSTEM_DIALOGS >/dev/null || true
}

restore_system_dialogs() {
    if [[ "$HIDE_ERROR_DIALOGS" == null ]]; then
        adb -s "$DEVICE" shell settings delete global hide_error_dialogs >/dev/null || true
    else
        adb -s "$DEVICE" shell settings put global hide_error_dialogs "$HIDE_ERROR_DIALOGS" || true
    fi
}

# The title of the window that has the focus ("Application Not Responding: com.android.systemui"), empty without one.
focused_window() { adb -s "$DEVICE" shell dumpsys window | sed -n 's/.*mCurrentFocus=Window{[^ ]* [^ ]* \(.*\)}.*/\1/p' | tr -d '\r' | head -1; }

run_android() {
    local apk
    # The build holds only the ABI of the device it was made for (above).
    apk="$({ ls -d "$APP_DIR"/bin/$CONFIG/$TFM/$RID/*-Signed.apk 2>/dev/null || true; } | head -1)"
    [[ -n "$apk" ]] || { echo "no $RID build under $APP_DIR/bin/$CONFIG/$TFM for $DEVICE: build without --no-build" >&2; exit 1; }
    adb -s "$DEVICE" install -r "$apk" >/dev/null
    adb -s "$DEVICE" shell am force-stop "$APP_ID"
    adb -s "$DEVICE" logcat -c
    local extras=(--ez autorun true --ez exit true)
    [[ -n "$SCENARIOS" ]] && extras+=(--es scenarios "$SCENARIOS")
    [[ -n "$PLACEMENT_TOLERANCE" ]] && extras+=(--es placementTolerance "$PLACEMENT_TOLERANCE")
    hide_system_dialogs
    adb -s "$DEVICE" shell am start -n "$ACTIVITY" "${extras[@]}" >/dev/null
    local waited=0 unfocused=0 window other=""
    until adb -s "$DEVICE" logcat -d | grep -q "${PREFIX}_DONE"; do
        sleep 2; waited=$((waited + 2))
        if [[ $waited -ge $TIMEOUT ]]; then log "timeout"; break; fi
        if [[ $waited -ge 20 ]] && ! adb -s "$DEVICE" shell pidof "$APP_ID" >/dev/null; then
            # It may have finished and exited since the check above.
            if ! adb -s "$DEVICE" logcat -d | grep -q "${PREFIX}_DONE"; then
                if adb -s "$DEVICE" logcat -d | grep "ANR in $APP_ID" >/dev/null; then
                    log "the app hung (an ANR) and Android ended it"
                else
                    log "the app is not running (crash?)"
                fi
            fi
            break
        fi
        window="$(focused_window || true)"
        if [[ "$window" != "$APP_ID/"* ]]; then unfocused=$((unfocused + 1)); other="${window:-none}"; fi
    done
    # A check or two is the app starting; more means something covers it.
    [[ $unfocused -lt 3 ]] || log "the app's window had no focus in $unfocused checks (last: $other): text input checks fail without it"
    adb -s "$DEVICE" logcat -d >"$OUT/logcat.log" || true # everything, for what the results don't say (other apps' dialogs, crashes)
    filter <"$OUT/logcat.log" >"$LOG" || true
    adb -s "$DEVICE" shell am force-stop "$APP_ID"
}

run_ios() {
    if ios_is_simulator; then
        xcrun simctl install "$DEVICE" "$(output "$RID/*.app")"
        timeout "$TIMEOUT" xcrun simctl launch --console --terminate-running-process "$DEVICE" "$APP_ID" "${app_args[@]}" 2>&1 | filter >"$LOG" || true
    elif [[ "$IOS_MLAUNCH" == true ]]; then
        # mlaunch directly (installs, then launches and waits): `dotnet build -t:Run` needs a build of the same invocation.
        # ${sdk[@]+...}: an empty array is "unbound" under set -u in macOS's bash 3.2.
        local mlaunch stdout="$OUT/ios.stdout" sdk=() launch_args=()
        mlaunch="$(find /usr/local/share/dotnet/packs "$HOME/.dotnet/packs" -path "*Microsoft.iOS.Sdk.${TFM%%-*}*/tools/bin/mlaunch" -type f 2>/dev/null | sort -V | tail -1 || true)" # find fails on a missing ~/.dotnet/packs
        [[ -n "$mlaunch" ]] || { echo "mlaunch not found (iOS workload)" >&2; exit 1; }
        if [[ -n "$XCODE" ]]; then
            [[ -d "$XCODE/Contents/Developer" ]] && XCODE="$XCODE/Contents/Developer"
            sdk=(--sdkroot "$XCODE")
        fi
        for arg in "${app_args[@]}"; do launch_args+=("--argument=$arg"); done
        : >"$stdout"
        "$mlaunch" ${sdk[@]+"${sdk[@]}"} --installdev "$(output "ios-arm64/*.app")" --devname "$DEVICE" >>"$OUT/build.log" 2>&1 \
            || { echo "install failed ($OUT/build.log)" >&2; exit 1; }
        timeout "$TIMEOUT" "$mlaunch" ${sdk[@]+"${sdk[@]}"} --launchdev "$(output "ios-arm64/*.app")" --devname "$DEVICE" --stdout "$stdout" \
            --wait-for-exit:true "${launch_args[@]}" >>"$OUT/build.log" 2>&1 || true
        grep -q "HE0032" "$OUT/build.log" && echo "mlaunch could not mount the developer image: pass --xcode with an older Xcode" >&2
        filter <"$stdout" >"$LOG" || true
    else
        xcrun devicectl device install app --device "$DEVICE" "$(output "ios-arm64/*.app")" >/dev/null
        timeout "$TIMEOUT" xcrun devicectl device process launch --console --terminate-existing --device "$DEVICE" "$APP_ID" "${app_args[@]}" 2>&1 | filter >"$LOG" || true
    fi
}

run_maccatalyst() {
    local binary
    # Without a RID the build makes a universal .app next to the per-architecture ones, and only it is signed with the
    # entitlements (allow-jit): CoreCLR (net11) JIT-compiles and is killed on its first JIT page in an unsigned one.
    binary="$(output "${RID:+$RID/}*.app/Contents/MacOS/MauiSkiaUi.DeviceTests")"
    timeout "$TIMEOUT" "$binary" "${app_args[@]}" 2>&1 | filter >"$LOG" || true
}

if [[ "$BUILD" == true ]]; then build; fi
log "running on $TARGET${DEVICE:+ ($DEVICE)}"
"run_$TARGET"

# ---- report --------------------------------------------------------------------------------------------------------

python3 - "$LOG" <<'PY'
import json, sys
lines = open(sys.argv[1]).read().splitlines()
results, detector, render, hosted, surface, reveal, input_check, keyboard, reader, services, gpu, done, errors = [], None, None, None, None, None, None, None, None, None, None, None, []
for line in lines:
    tag, _, payload = line.partition(" ")
    if tag == "SKUILEAK":
        results.append(json.loads(payload))
    elif tag == "SKUILEAK_DETECTOR":
        detector = json.loads(payload)
    elif tag == "SKUILEAK_RENDER":
        render = json.loads(payload)
    elif tag == "SKUILEAK_HOSTED":
        hosted = json.loads(payload)
    elif tag == "SKUILEAK_SURFACE":
        surface = json.loads(payload)
    elif tag == "SKUILEAK_REVEAL":
        reveal = json.loads(payload)
    elif tag == "SKUILEAK_INPUT":
        input_check = json.loads(payload)
    elif tag == "SKUILEAK_KEYBOARD":
        keyboard = json.loads(payload)
    elif tag == "SKUILEAK_READER":
        reader = json.loads(payload)
    elif tag == "SKUILEAK_SERVICES":
        services = json.loads(payload)
    elif tag == "SKUILEAK_GPU":
        gpu = json.loads(payload)
    elif tag == "SKUILEAK_DONE":
        done = payload
    elif tag == "SKUILEAK_START":
        print(payload)
    elif tag == "SKUILEAK_ERROR":
        errors.append(payload)
for check, name in ((render, "rendering"), (hosted, "hosted"), (surface, "surface"), (reveal, "reveal"), (input_check, "input"), (keyboard, "keyboard"), (reader, "reader"), (services, "services"), (gpu, "gpu"), (detector, "detector")):
    if check:
        print(f"{name:9} {check['Status']:4}  {check['Details']}")
for r in results:
    print(f"{r['Status']:4}  {r['Name']:22} {r['Seconds']:5.1f}s  {r['Details']}")
failed = [r for r in results if r["Status"] != "Pass"]
for e in errors:
    print("ERROR", e)
if done is None:
    print("the run did not finish (crash or timeout); see the log")
ok = (done is not None and not failed and not errors
      and all(check is not None and check["Status"] == "Pass" for check in (detector, render, hosted, surface, reveal, input_check, keyboard, services, gpu)))
print(f"\n{len(results) - len(failed)}/{len(results)} passed" + ("" if ok else " — FAILED"))
sys.exit(0 if ok else 1)
PY
