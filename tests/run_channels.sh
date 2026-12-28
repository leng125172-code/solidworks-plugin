#!/usr/bin/env bash
# Offline P05/P06 geometry only. No connection to a CAD test desktop.
set -euo pipefail
cd "$(dirname "$0")/.."
python3 tests/v1_atlas.py --cases P05 P06
run_freecad_python() {
    if [[ -n "${FREECAD_USR:-}" ]]; then
        LD_LIBRARY_PATH="$FREECAD_USR/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
        PYTHONPATH="$FREECAD_USR/lib${PYTHONPATH:+:$PYTHONPATH}" \
            "$FREECAD_USR/bin/python" "$@"
    else
        python3 "$@"
    fi
}
run_freecad_python tests/check_reference_solids.py
run_freecad_python examples/channel_probe.py --check
dotnet run --project tests/geometry -c Release
