#!/usr/bin/env bash
#
# Build and run MauiSkiaUiDemo on a device: this Mac (Mac Catalyst) unless you name another.
# A thin front end to device_verify.sh, without its checklist; every option of that script works here.
#
#   scripts/run_demo.sh                    # Mac Catalyst
#   scripts/run_demo.sh "iPhone 17"        # an iOS simulator or device, by name or UDID
#   scripts/run_demo.sh -p android         # pick from the connected Android devices and emulators
#   scripts/run_demo.sh -p ios             # pick from the iOS simulators and devices
#   scripts/run_demo.sh -l                 # list the devices
#   scripts/run_demo.sh --net 10           # the .NET 10 line
#   scripts/run_demo.sh --run              # launch the installed app again, no build
#
set -euo pipefail

resolve_script_dir() {   # follows symlinks, such as run_demo.sh in the repo root
    local source="${BASH_SOURCE[0]}"
    local dir
    while [[ -L "$source" ]]; do
        dir="$(cd "$(dirname "$source")" && pwd)"
        source="$(readlink "$source")"
        [[ "$source" != /* ]] && source="$dir/$source"
    done
    cd "$(dirname "$source")" && pwd
}

SCRIPT_DIR="$(resolve_script_dir)"

if [[ "${1:-}" == "-h" || "${1:-}" == "--help" ]]; then
    sed -n '3,12p' "$SCRIPT_DIR/run_demo.sh" | sed 's/^# \{0,1\}//'
    echo
    echo "Options (from device_verify.sh):"
    "$SCRIPT_DIR/device_verify.sh" --help | sed -n '/^Options:/,/^Examples:/p' | sed '1d;$d'
    exit 0
fi

# Options of device_verify.sh that take a value (keep in step with its parse_args); the rest are flags.
# Anything else is the device.
takes_value() {
    case "$1" in
        -p|-c|-r|-P|--property|--net|--checklist|--phase) return 0 ;;
        *) return 1 ;;
    esac
}

pick_device=true   # true: no device, platform or list asked for, so this Mac
args=("$@")
i=0
while [[ $i -lt ${#args[@]} ]]; do
    arg="${args[$i]}"
    next="${args[$((i + 1))]:-}"
    case "$arg" in
        -p|-l|--list) pick_device=false ;;
        -*) ;;
        *) pick_device=false ;;   # a device name or id
    esac
    if takes_value "$arg"; then
        i=$((i + 2))
    elif [[ "$arg" == "--screenshot" && -n "$next" && "$next" != -* ]]; then
        i=$((i + 2))   # --screenshot DIR: the folder is optional, as in device_verify.sh
    else
        i=$((i + 1))
    fi
done

if [[ "$pick_device" == true ]]; then
    set -- mac "$@"   # first, so a trailing --screenshot does not take it as its folder
fi

exec "$SCRIPT_DIR/device_verify.sh" --no-checklist "$@"
