#!/bin/bash
set -euo pipefail
host=${SW_TEST_HOST:-win10}
[[ "$host" =~ ^[a-zA-Z0-9][a-zA-Z0-9_.-]*$ ]] || { echo 'Invalid SSH alias' >&2; exit 2; }
cd "$(dirname "$0")"
pkg=microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg
cd .offline-cache
echo "8a7e348538e7eb91351696911689f49e3d4f63f8bab517432bbe159b8b1104a2  $pkg" | sha256sum -c -
ssh -o BatchMode=yes "$host" 'powershell -NoProfile -NonInteractive -Command "New-Item -ItemType Directory -Path AppData\Local\SWOffline\feed -Force | Out-Null"'
scp -q -o BatchMode=yes "$pkg" "$host":AppData/Local/SWOffline/feed/
