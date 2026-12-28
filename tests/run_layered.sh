#!/usr/bin/env bash
# B01-B10 layered plate. No connection to SOLIDWORKS.
set -euo pipefail
cd "$(dirname "$0")/.."
python3 tests/v1_atlas.py --cases B01 B02 B03 B04 B05 B06 B07 B08 B09 B10
if [[ -n "${FREECAD_USR:-}" ]]; then
    LD_LIBRARY_PATH="$FREECAD_USR/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
    PYTHONPATH="$FREECAD_USR/lib${PYTHONPATH:+:$PYTHONPATH}" \
        "$FREECAD_USR/bin/python" tests/check_slot_fragments.py
else
    python3 tests/check_slot_fragments.py
fi
dotnet run --project tests/geometry -c Release
