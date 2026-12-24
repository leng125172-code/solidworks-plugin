#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p reports
dest=$(mktemp -d reports/stability-XXXXXXXX)
echo "Reports: $dest"
if (( $# == 0 )); then set -- baseline baseline com com test test; fi
i=0
for mode in "$@"; do
    case "$mode" in baseline|com|test) ;; *) exit 2;; esac
    ((++i))
    file="$dest/$i-$mode.json"
    ./sw.sh "$mode" | tee "$file"
    python3 - "$file" "$mode" <<'PY'
import json,sys
r=json.load(open(sys.argv[1]))
assert r['mode']==sys.argv[2] and r['status']=='passed' and r['phase']=='done'
assert r['closed'] and r['exitRequested'] and r['exitCode']==0 and r['exitOk']
assert r['eventCheck']=='clear' and not r.get('faults') and r['remainingPids']==[]
assert not r['errorReport'] and r['remaining']==0 and r['observationSeconds']>=10
if r['mode']!='baseline':
    assert r['revision']=='29.5.1' and r['beforeClose']==0
    assert r['detachedAt']<=r['closeRequestedAt']<=r['observedAt']
if r['mode']=='test':
    assert r['beforeUnload']==0 and r['trialEnded']<=r['unloadedAt']<=r['detachedAt']
    assert r['loadCode']==r['unloadCode']==0 and r['loaded'] and r['unloaded']
else: assert not (r['loaded'] or r['unloaded'])
PY
done
