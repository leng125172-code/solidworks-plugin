#!/usr/bin/env bash
# Sequential tests on the dedicated Host-only desktop. Stop at the first failure.
set -euo pipefail
cd "$(dirname "$0")/.."
if (( $# == 0 )); then set -- panel window slotguard closeslot tripleslot parallelslot offsetslot dualslot slotmix slots views holes mixed stepped; fi
for mode in "$@"; do
    case "$mode" in
        coordgap|titlerestart|restart|partpanel|partwindow|panel|window|partslots|missingdim|slotguard|closeslot|tripleslot|parallelslot|offsetslot|dualslot|slotmix|slots|views|bores|a4auto|a4part|precision|largepart|frompart|holes|teeslot|partteeslot|dovetail|partdovetail|deepchannel|partdeepchannel|crosschannel|partcrosschannel|layered|partlayered|layeredpair|partlayeredpair|draftonly|mixed|stepcontrol|stepload|stepcancel|stepcopy|stepcoords|stepnotes|stepdrain|steppending|steppreview|stepreopen|stepexit|stepped) ;;
        *) echo "Unknown test: $mode" >&2; exit 2 ;;
    esac
done
python3 tests/v1_atlas.py --cases "$@"
for mode in "$@"; do
    echo "Running $mode"
    if [[ "$mode" == titlerestart ]]; then
        ./sw.sh titlesave
        ./sw.sh remove
        ./sw.sh titleload
        ./sw.sh remove
        python3 tests/check_title_restart.py
        continue
    fi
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
        partslots|missingdim|slotguard|closeslot|tripleslot|parallelslot|offsetslot|dualslot|slotmix|slots) python3 tests/check_slots.py "$mode" ;;
        bores|views|stepcontrol|stepload|stepcancel|stepcopy|stepcoords|stepnotes|stepdrain|steppending|steppreview|stepreopen|stepexit|stepped) python3 tests/check_views.py "$mode" ;;
        a4auto|a4part|precision|largepart|frompart|holes) python3 tests/check_holes.py "$mode" ;;
        coordgap) python3 tests/check_coordgap.py ;;
        teeslot|partteeslot|dovetail|partdovetail) python3 tests/check_undercut.py "$mode" ;;
        deepchannel|partdeepchannel|crosschannel|partcrosschannel) python3 tests/check_channel.py "$mode" ;;
        layered|partlayered|layeredpair|partlayeredpair) python3 tests/check_layered.py "$mode" ;;
        draftonly|mixed) python3 tests/fetch_mixed.py "$mode" ;;
    esac
done
