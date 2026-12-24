#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
target=AppData/Local/SWOffline
sshcmd() { ssh -o BatchMode=yes -o ConnectTimeout=8 win11 "$@"; }
mkdir -p reports
case "$1" in
 build)
   scp -q -o BatchMode=yes offline/*.{cs,csproj,ps1,Config} win11:$target/
   config=offline/templates.json
   if [[ -f offline/templates.local.json ]]; then config=offline/templates.local.json; fi
   scp -q -o BatchMode=yes "$config" win11:$target/templates.json
   sshcmd 'powershell -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File AppData\Local\SWOffline\build.ps1' | tee reports/build.log ;;
 review|views|slotmix|slots|steppreview|stepreopen|stepped|bores|holes|draftonly|mixed|dense|drawing|baseline|com|test|status|remove)
   sshcmd "powershell -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File AppData\\Local\\SWOffline\\task.ps1 $1" | tee "reports/$1.log" ;;
 *) echo "usage: ./sw.sh build|review|views|slotmix|slots|steppreview|stepreopen|stepped|bores|holes|draftonly|mixed|dense|drawing|baseline|com|test|status|remove"; exit 2;;
esac
