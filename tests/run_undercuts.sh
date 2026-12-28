#!/usr/bin/env bash
# G02/G03 reference specimens only. No connection to SOLIDWORKS.
set -euo pipefail
cd "$(dirname "$0")/.."
python3 tests/v1_atlas.py --cases G02 G03
if [[ -n "${FREECAD_USR:-}" ]]; then
    LD_LIBRARY_PATH="$FREECAD_USR/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
    PYTHONPATH="$FREECAD_USR/lib${PYTHONPATH:+:$PYTHONPATH}" \
        "$FREECAD_USR/bin/python" tests/check_undercut_solids.py
else
    python3 tests/check_undercut_solids.py
fi
dotnet run --project tests/geometry -c Release
