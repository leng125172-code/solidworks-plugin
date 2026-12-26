#!/usr/bin/env bash
# Sequential tests on the dedicated Host-only desktop. Stop at the first failure.
set -euo pipefail
cd "$(dirname "$0")/.."
if (( $# == 0 )); then set -- panel window dualslot slotmix slots views holes mixed stepped; fi
for mode in "$@"; do
    case "$mode" in
        restart|partpanel|partwindow|panel|window|partslots|dualslot|slotmix|slots|views|a4part|precision|largepart|frompart|holes|draftonly|mixed|stepcontrol|stepload|stepcancel|stepcopy|stepcoords|stepnotes|stepdrain|steppending|steppreview|stepreopen|stepexit|stepped) ;;
        *) echo "Unknown test: $mode" >&2; exit 2 ;;
    esac
done
for mode in "$@"; do
    echo "Running $mode"
    if [[ "$mode" == restart ]]; then
        ./sw.sh profilesave
        ./sw.sh remove
        ./sw.sh profileload
        ./sw.sh remove
        python3 tests/check_holes.py profileload
        continue
    fi
    ./sw.sh "$mode"
    ./sw.sh remove
    case "$mode" in
        partpanel|partwindow|panel|window) python3 tests/check_window.py "$mode" ;;
        partslots|dualslot|slotmix|slots) python3 tests/check_slots.py "$mode" ;;
        views|stepcontrol|stepload|stepcancel|stepcopy|stepcoords|stepnotes|stepdrain|steppending|steppreview|stepreopen|stepexit|stepped) python3 tests/check_views.py "$mode" ;;
        a4part|precision|largepart|frompart|holes) python3 tests/check_holes.py "$mode" ;;
        draftonly|mixed) python3 tests/fetch_mixed.py "$mode" ;;
    esac
done
