#!/usr/bin/env bash
# B01-B10 and X15 layered plates. No connection to SOLIDWORKS.
set -euo pipefail
cd "$(dirname "$0")/.."
python3 tests/v1_atlas.py --cases B01 B02 B03 B04 B05 B06 B07 B08 B09 B10
for check in tests/check_slot_fragments.py tests/check_layered_sections.py tests/check_x15.py tests/check_mixed_blind.py tests/check_mixed_tip.py tests/check_mixed_sink.py tests/check_mixed_shoulder.py tests/check_mixed_steps.py tests/check_mixed_window.py; do
    if [[ -n "${FREECAD_USR:-}" ]]; then
        LD_LIBRARY_PATH="$FREECAD_USR/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
        PYTHONPATH="$FREECAD_USR/lib${PYTHONPATH:+:$PYTHONPATH}" \
            "$FREECAD_USR/bin/python" "$check"
    else
        python3 "$check"
    fi
done
dotnet run --project tests/geometry -c Release
