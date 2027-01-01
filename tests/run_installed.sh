#!/usr/bin/env bash
# Run on an already installed candidate. Do not install, replace or uninstall it here.
set -euo pipefail
cd "$(dirname "$0")/.."
[[ ${SW_TEST_HOST:-win10} == win10 ]] || { echo 'Only the isolated Win10 desktop is supported' >&2; exit 2; }
stage=${1:?Provide the engineer staging directory}
shift
(cd "$stage" && sha256sum --check SHA256SUMS)
if (( $# == 0 )); then set -- engmenu engclose engholes engslots; fi
restart=false
if (( $# == 1 )) && [[ $1 == titles ]]; then
    set -- engtitlesave engtitleload
elif (( $# == 1 )) && [[ $1 == engh13change ]]; then
    origin=${SW_H13_CHANGE_SOURCE:?Set this to a verified engh13part or engh13drawing directory}
    [[ -d "$origin" && "$origin/../.." -ef "$stage" ]] || { echo 'Mismatched source stage' >&2; exit 2; }
elif (( $# == 1 )) && [[ $1 == restart ]]; then
    restart=true
    set -- engsave engload
else
    for mode in "$@"; do
        case "$mode" in engassembly|engbm02conflict|engbm02conflictdrawing|engbm02part|engbm02suppressedpart|engbm02suppresseddrawing|engbm02lhpart|engbm02lhdrawing|engbm02finepart|engbm02finedrawing|engbm02depthpart|engbm02depthdrawing|engbm02thinpart|engbm02thindrawing|engbm02compoundpart|engbm02compounddrawing|engbm02tappart|engbm02drawing|engbm02tapdrawing|engmenu|engcoordgap|engrepeat|engbundle|engholes|engarcslotpart|engarcslotdrawing|engnotchpart|engnotchdrawing|engr3frontpart|engr3frontdrawing|engr3rearpart|engr3reardrawing|engeqbevelpart|engeqbeveldrawing|engdifbevelpart|engdifbeveldrawing|engouterroundpart|engouterrounddrawing|enginnerroundpart|enginnerrounddrawing|engangleypart|engangleydrawing|enganglezpart|enganglezdrawing|engraisedsteppart|engraisedstepdrawing|engraisedribpart|engraisedribdrawing|engraisedbosspart|engraisedbossdrawing|engdeepchannelpart|engdeepchanneldrawing|engcrosschannelpart|engcrosschanneldrawing|engh07part|engh07drawing|engh08part|engh08drawing|engh12part|engh12drawing|engh13part|engh13drawing|engtemplate|engclose|engslots|engxspace|engspace|engmissingdim|engblock|engreview|engstepped|engpanel|engpartpanel) ;; *) exit 2;; esac
    done
fi
out=$(mktemp -d "$stage/acceptance-XXXXXXXX")
echo "Installed results: $out"
for mode in "$@"; do
    mkdir "$out/$mode"
    ./sw.sh "$mode" 2>&1 | tee "$out/$mode/controller.log"
    ./sw.sh remove
    cmp "reports/$mode.log" "$(sed -n 's/^Trial evidence: //p' "$out/$mode/controller.log")/output.log"
    cp "reports/$mode.log" "$out/$mode/result.json"
    python3 tests/check_engineer.py "$mode" "$stage"
    case "$mode" in
        engrepeat) python3 tests/check_repeat.py "$out/$mode" --fetch; continue ;;
        engtitlesave) continue ;;
        engtitleload) python3 tests/check_title_restart.py --installed "$out"; continue ;;
        engstepped)
            python3 tests/check_views.py "$mode"
            files=(engstepped.pdf engstepped-12mm.pdf) ;;
        engpanel|engpartpanel)
            python3 tests/check_installed_panel.py "$mode" "$stage" "$out/$mode" --fetch
            continue ;;
        engassembly)
            python3 -B tests/check_assembly.py "$out/$mode"
            continue ;;
        engbm02conflict|engbm02conflictdrawing) python3 -B tests/check_bm02_conflict.py "$stage" "$out/$mode" --fetch; continue ;;
        engbm02part|engbm02suppressedpart|engbm02suppresseddrawing|engbm02lhpart|engbm02lhdrawing|engbm02finepart|engbm02finedrawing|engbm02depthpart|engbm02depthdrawing|engbm02thinpart|engbm02thindrawing|engbm02compoundpart|engbm02compounddrawing|engbm02tappart|engbm02drawing|engbm02tapdrawing)
            python3 -B tests/check_installed_bm02.py "$stage" "$out/$mode" --mode "$mode" --fetch
            continue ;;
        engarcslotpart|engarcslotdrawing|engnotchpart|engnotchdrawing|engr3frontpart|engr3frontdrawing|engr3rearpart|engr3reardrawing|engeqbevelpart|engeqbeveldrawing|engdifbevelpart|engdifbeveldrawing|engouterroundpart|engouterrounddrawing|enginnerroundpart|enginnerrounddrawing|engangleypart|engangleydrawing|enganglezpart|enganglezdrawing|engraisedsteppart|engraisedstepdrawing|engraisedribpart|engraisedribdrawing|engraisedbosspart|engraisedbossdrawing|engdeepchannelpart|engdeepchanneldrawing|engcrosschannelpart|engcrosschanneldrawing|engh07part|engh07drawing|engh08part|engh08drawing|engh12part|engh12drawing)
            python3 -B tests/check_installed_h07.py "$stage" "$out/$mode" --fetch
            continue ;;
        engh13change)
            fixture=$(python3 -c 'import sys,json; print(json.load(open(sys.argv[1]))["trial"]["fixtureId"])' "$out/$mode/result.json")
            [[ $fixture =~ ^[0-9a-f]{32}$ ]]
            for name in demo.SLDPRT demo-复核.SLDDRW; do
                scp -q -o BatchMode=yes "win10:AppData/Local/SWOffline/fixtures/$fixture/$name" "$out/$mode/$name"
            done
            python3 -B tests/check_h13_change.py "$origin" --result "$out/$mode"
            continue ;;
        engh13part|engh13drawing)
            python3 tests/check_installed_h13.py "$stage" "$out/$mode" --mode "$mode"
            continue ;;
        engholes) python3 tests/check_holes.py "$mode"; files=(engholes.pdf) ;;
        engslots|engclose) python3 tests/check_slots.py "$mode"; files=("$mode.pdf" "$mode-12.pdf") ;;
        engbundle)
            id=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["runId"])' "$out/$mode/result.json")
            [[ $id =~ ^[0-9a-f]{32}$ ]]
            scp -q -o BatchMode=yes "win10:AppData/Local/SWOffline/fixtures/$id/03-*/02-*/demo-*/demo-*.pdf" "$out/$mode/holes.pdf"
            PYTHONPATH=tests python3 -c 'import sys; from pathlib import Path; from check_holes import check_sheet; check_sheet(Path(sys.argv[1]),default_part=True)' "$out/$mode/holes.pdf"
            continue ;;
        engmenu|engcoordgap|engtemplate|engxspace|engspace|engmissingdim|engblock|engreview|engsave) continue ;;
        engload) python3 tests/check_holes.py "$mode"; files=(engload.pdf) ;;
    esac
    for file in "${files[@]}"; do
        cp "reports/$file" "$out/$mode/$file"
    done
    if [[ $mode == engstepped ]]; then
        python3 tests/check_installed_step.py "$stage" "$out/$mode" --live
    fi
done
if [[ $restart == true ]]; then
    read -r save load digest < <(python3 - "$out" <<'PY'
import json, re, sys
from pathlib import Path
saved,loaded=(json.loads((Path(sys.argv[1])/mode/'result.json').read_bytes()) for mode in ('engsave','engload'))
values=[saved['runId'],loaded['runId'],saved['profileHash']]
if not all(re.fullmatch('[a-f0-9]{32}',v) for v in values[:2]) or not re.fullmatch('[A-F0-9]{64}',values[-1]):
    raise SystemExit('Bad archive identity')
print(*values)
PY
)
    ssh -o BatchMode=yes win10 "powershell -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File AppData\\Local\\SWOffline\\ArchiveTestProfile.ps1 $save $load $digest" | tee "$out/archive.log"
fi
