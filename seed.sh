#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
pkg=microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg
cd .offline-cache
echo "8a7e348538e7eb91351696911689f49e3d4f63f8bab517432bbe159b8b1104a2  $pkg" | sha256sum -c -
ssh -o BatchMode=yes win11 'powershell -NoProfile -NonInteractive -Command "New-Item -ItemType Directory -Path AppData\Local\SWOffline\feed -Force | Out-Null"'
scp -q -o BatchMode=yes "$pkg" win11:AppData/Local/SWOffline/feed/
