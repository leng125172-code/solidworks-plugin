#!/bin/bash
set -euo pipefail
# Parse the complete controller before dispatch. A long-running trial must
# never resume parsing a newer on-disk revision after publishing its log.
{
host=${SW_TEST_HOST:-win10}
[[ "$host" =~ ^[a-zA-Z0-9][a-zA-Z0-9_.-]*$ ]] || { echo 'Invalid SSH alias' >&2; exit 2; }
if [[ ("$1" == engh13part || "$1" == engh13drawing || "$1" == engh13change) && "$host" != win10 ]]; then
   echo 'Installed H13 requires the dedicated Win10 desktop' >&2; exit 2
fi
if [[ ("$1" == engassembly || "$1" == engh07part || "$1" == engh07drawing) && ( "$host" != win10 || -n ${SW_H13_PROFILE_SHA256:-} ) ]]; then
   echo 'Installed H07 requires dedicated Win10 and factory defaults' >&2; exit 2
fi
cd "$(dirname "$0")"
target=AppData/Local/SWOffline
sshcmd() { ssh -o BatchMode=yes -o ConnectTimeout=8 "$host" "$@"; }
mkdir -p reports/runs
if [[ "$1" != status ]]; then
   exec 9>reports/runs/controller.lock
   flock -n 9 || { echo "A local controller is active" >&2; exit 1; }
fi
# A rejected start, SSH failure or interrupted pipe must not truncate evidence.
capture_trial() {
   local mode="$1" run id policy=""
   if [[ "$host" == win10 ]]; then policy=" -DedicatedDesktop"; fi
   if [[ ("$mode" == engh13part || "$mode" == engh13drawing || "$mode" == engh13change) && -n ${SW_H13_PROFILE_SHA256:-} ]]; then
       [[ $SW_H13_PROFILE_SHA256 =~ ^[A-Fa-f0-9]{64}$ ]] || { echo 'Invalid H13 profile SHA256' >&2; exit 2; }
       policy+=" -H13ProfileHash ${SW_H13_PROFILE_SHA256^^}"
   fi
   if [[ "$mode" == engh13change ]]; then
       local source=${SW_H13_CHANGE_SOURCE:?Use an installed H13 delivery directory}
       python3 -B tests/check_h13_change.py "$source" --pin
       scp -q -o BatchMode=yes "$source/H13.change" "$host:$target/fixtures/H13.change"
   fi
   id=$(python3 -c 'import uuid; print(uuid.uuid4().hex)')
   run="reports/runs/$mode-$id"
   mkdir "$run"
   echo "Trial evidence: $run" >&2
   if [[ -f reports/$mode.log ]]; then
       mv "reports/$mode.log" "$run/previous.log"
   fi
   sshcmd "powershell -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File AppData\\Local\\SWOffline\\task.ps1 $mode$policy -RunId $id" | tee "$run/output.log"
   python3 - "$run/output.log" "$mode" "$id" "$host" <<'PYTHON'
import json,sys,re,os
with open(sys.argv[1],encoding='utf-8-sig') as file:
    result=json.load(file)
def installed_delivery(data):
    trial=data.get('trial')
    if not isinstance(trial,dict):
        return False
    expected=dict(stage='passed',entryPoint='SLDPRT',h13Bound='12',h13Views='3',h13ReviewButton='available',
                  h13ThreadFirst='H10/H11',h13ReopenedThreadFirst='H10/H11',
                  draftPair='saved',h13Delivery='SLDDRW+PDF',h13Reopened='3',h13Source='unchanged')
    digests=['h13PdfSha256','h13DrawingSha256','partHash']
    h07=sys.argv[2] in ('engh07part','engh07drawing')
    if h07:
        expected=dict(stage='passed',entryPoint='SLDPRT',h07Bound='H07',h07Reopened='3',
                      h07Source='unchanged',draftPair='saved',h07ReviewButton='available',h07Formats='default',h07Delivery='SLDDRW+PDF',h07Rim='75,45,15')
        digests=['h07PdfSha256','h07DrawingSha256','partHash']
        if trial.get('h07SheetMm') not in ('210x297','420x297'):
            return False
        for prefix in ('h07Work','h07Saved'):
            for suffix,value in dict(X='0,75',Y='0,45,90',Widths='120',XOverrides='0',YOverrides='0',
                                     Views='3',Sections='0',Face='front',Marks='D6:THRU,D10:Z10,D15:Z4',References='verified').items():
                expected[prefix+suffix]=value
            for axis,count in (('X',2),('Y',3)):
                refs=trial.get(prefix+axis+'Refs')
                if (not isinstance(refs,str) or len(refs.split('/'))!=count or
                        not all(re.fullmatch(r'[ES](?:\+[ES])*',ref) and 'E' in ref for ref in refs.split('/'))):
                    return False
        if sys.argv[2]=='engh07drawing':
            expected.update(entryPoint='SLDDRW',h07Delivery='SLDDRW+PDF+DWG+DXF',
                        h07Formats='default/none/DWG/all',h07Input='unchanged',h07Initial='3/0/0',
                            h07KeptX='0,75',h07Repeat='unchanged')
            digests.extend(['h07InputSha256','h07DwgSha256','h07DxfSha256'])
        elif any(k.startswith(('h07Input','h07Initial','h07KeptX','h07Repeat','h07OpenLock','h07Dwg','h07Dxf')) for k in trial):
            return False
        if (data.get('inputPolicy')!='dedicated-win10' or 'inputChanged' in data
                or data.get('moduleBeforeLoad') is not False or any(k.startswith('h13') for k in data)
                or any(k.startswith(('h13','h07Cut','h07Section','h07Preview','h07Auxiliary','h07Discard','h07Pilot','h07Blockers','h07Check','draftDiscard','deliveryBlocked')) for k in trial)):
            return False
    elif sys.argv[2]=='engh13change':
        expected=dict(stage='passed',entryPoint='SLDDRW',h13Before='5/5',h13After='6/5',h13Callouts='6/5',
                      h13Stale='review-H20',h13ReviewReturned='idle',h13Source='unchanged',h13Dimensions='23/1/0')
        digests.append('h13ChangedSha256')
        origin=trial.get('h13Origin')
        if (data.get('inputPolicy')!='dedicated-win10' or 'inputChanged' in data
                or not isinstance(origin,str) or not re.fullmatch('[a-f0-9]{32}',origin)
                or origin==trial.get('fixtureId') or any(k in trial for k in ('draftPair','h13Delivery'))):
            return False
    elif sys.argv[2]=='engh13drawing':
        expected.update(entryPoint='SLDDRW',h13Input='unchanged',h13Initial='6/0/0',
                        h13KeptX='0,15,45,75,105,120',h13Repeat='unchanged')
        digests.append('h13InputSha256')
    elif any(k.startswith(('h13Input','h13Initial','h13KeptX','h13Repeat')) for k in trial):
        return False
    if any(trial.get(k)!=v for k,v in expected.items()):
        return False
    if any(k.startswith(('h13Preview','h13Auxiliary','h13Discard','h13Pilot','h13Section',
                         'h13Check','h13Blockers','deliveryBlocked'))
           for k in trial):
        return False
    def valid(d,k,pattern):
        return isinstance(d.get(k),str) and re.fullmatch(pattern,d[k])
    if (not valid(trial,'fixtureId','[a-f0-9]{32}')
            or not all(valid(trial,k,'[a-f0-9]{64}') for k in digests)
            or len({trial[k] for k in digests})!=len(digests)
            or not all(valid(data,k,'[A-F0-9]{64}') for k in ('engineerHash','probeHash','templateHash'))
            or data['probeHash']==data['engineerHash']):
        return False
    if not h07:
        pin=os.environ.get('SW_H13_PROFILE_SHA256','').upper()
        identity=data.get('h13Template')
        if (not isinstance(identity,dict) or identity.get('source')!=('configured' if pin else 'factory')
                or identity.get('config')!=(pin or data['templateHash'])
                or any(not valid(identity,key,'[A-F0-9]{64}') for key in ('config','drawing','format'))
                or any(identity.get(key)!=trial.get('h13Template_'+key) for key in ('source','config','drawing','format'))):
            return False
    if not valid(data,'commandIds','[1-9][0-9]{0,4}(,[1-9][0-9]{0,4}){2}'):
        return False
    files_verified='h07FilesVerified' if h07 else 'h13FilesVerified'
    ids=data['commandIds'].split(',')
    return (len(set(ids))==3 and all(int(n)<=65535 for n in ids)
            and trial.get('commandIds')==data['commandIds']
            and data.get('revision')=='29.5.1' and data.get('closeMethod')=='WM_CLOSE'
            and data.get('detachedAt') and data.get('preloaded') is False
            and not any(k in data for k in ('beforeRegister','registerRequestedAt','registeredAt'))
            and all(data.get(k) is True for k in ('loaded','installModule','unloaded',files_verified))
            and all(type(data.get(k)) is int and data[k]==0 for k in
                    ('loadCode','beforeUnload','unloadCode','beforeClose')))

input_ok=(result.get('inputChanged') is False and 'inputPolicy' not in result or
          sys.argv[4]=='win10' and result.get('inputPolicy')=='dedicated-win10' and 'inputChanged' not in result)
if (result.get('runId')!=sys.argv[3] or result.get('mode')!=sys.argv[2]
        or (sys.argv[2] in ('baseline','sysclose') and (
            result.get('closeMethod')!=('SC_CLOSE' if sys.argv[2]=='sysclose' else 'WM_CLOSE')
            or not input_ok or result.get('loaded') is not False))
        or (sys.argv[2] in ('syscom','systest','a4auto','bores','h13') and (
            result.get('closeMethod')!='SC_CLOSE' or not input_ok
            or not re.match(r'^29[.]5[.]1(?:[.]|$)',str(result.get('revision')))
            or not result.get('detachedAt') or type(result.get('beforeClose')) is not int
            or result['beforeClose']!=0 or result.get('loaded') is not (sys.argv[2]!='syscom')
            or result.get('unloaded') is not (sys.argv[2]!='syscom')))
        or (sys.argv[2] in ('systest','a4auto','bores','h13') and any(type(result.get(k)) is not int or result[k]!=0
            for k in ('beforeRegister','loadCode','beforeUnload','unloadCode')))
        or (sys.argv[2]=='engassembly' and (result.get('inputPolicy')!='dedicated-win10'
            or result.get('moduleBeforeLoad') is not False or result.get('preloaded') is not False
            or result.get('closeMethod')!='WM_CLOSE' or not isinstance(result.get('trial'),dict)
            or any(result['trial'].get(k)!=v for k,v in [('entryPoint','SLDASM'),('stage','passed'),
                ('assemblySource','unchanged'),('assemblyProperties','verified'),('assemblyExport','PDF'),
                ('assemblySelected','1/2'),('assemblyUnique','1'),('assemblyCancel','clean'),('assemblyReturn','active')])))
        or (sys.argv[2]=='h13' and (not isinstance(result.get('trial'),dict)
            or result['trial'].get('stage')!='passed' or result['trial'].get('h13Bound')!='12'))
        or (sys.argv[2] in ('engh07part','engh07drawing','engh13part','engh13drawing','engh13change') and not installed_delivery(result))
        or (sys.argv[2]=='a4auto' and (not isinstance(result.get('trial'),dict) or any(
            result['trial'].get(k)!=v for k,v in [('stage','passed'),('entryPoint','SLDPRT'),
            ('paperChoice','factory-A4'),('sheetMm','210x297'),('holeScales','1/1/0.8'),
            ('draftSource','unchanged'),('draftPair','saved'),('draftDiscard','clean')])))
        or (sys.argv[2]=='bores' and (not isinstance(result.get('trial'),dict) or any(
            result['trial'].get(key)!=expected for key,expected in
            [('stage','passed'),('reopened','6+1+0'),('changedPair','4->5'),('issues','0')])))
        or result.get('probeCleanup') is not True
        or type(result.get('monitorsBefore')) is not int or result['monitorsBefore']!=0
        or result.get('monitorPids')!=[]
        or type(result.get('monitorCorePercent')) not in (float,int)
        or not 0<=result['monitorCorePercent']<50
        or result.get('phase')!='done' or result.get('status')!='passed'
        or result.get('exitOk') is not True or result.get('closed') is not True
        or result.get('exitRequested') is not True or result.get('errorReport') is not False
        or any(type(result.get(k)) is not int or result[k]!=0 for k in ('exitCode','remaining'))
        or result.get('observationSeconds',0)<10 or result.get('faults') or 'timeout' in result
        or result.get('eventCheck')!='clear' or result.get('remainingPids')!=[]):
    raise SystemExit("Rejected incomplete or mismatched trial")
PYTHON
   cp "$run/output.log" "$run/latest.tmp"
   mv "$run/latest.tmp" "reports/$mode.log"
}
case "$1" in
 build|engineer)
   sshcmd 'powershell -NoProfile -NonInteractive -Command "if ((Get-Process SLDWORKS -ea 0) -or ([int](Get-ScheduledTask -TaskName SWOffline-2021-Probe -ea 0).State -in 2,4)) {exit 1}"' || { echo 'Build stopped: check CAD and task state' >&2; exit 1; }
   scp -q -o BatchMode=yes offline/*.{cs,csproj,ps1,Config} "$host":$target/
   if [[ "$1" == build ]]; then scp -q -o BatchMode=yes examples/H13.properties "$host":$target/H13.properties; fi
   config=offline/templates.json
   if [[ -f offline/templates.local.json ]]; then config=offline/templates.local.json; fi
   scp -q -o BatchMode=yes "$config" "$host":$target/templates.json
   script=build.ps1
   if [[ "$1" == engineer ]]; then
       script=BuildEngineer.ps1
       # Never use the workstation's private template overrides as distribution defaults.
       scp -q -o BatchMode=yes offline/templates.json "$host":$target/engineer-defaults.json
   fi
   sshcmd "powershell -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File AppData\\Local\\SWOffline\\$script" | tee "reports/$1.log"
   if [[ "$1" == engineer ]]; then
       digest=$(tr -d '\r' <reports/engineer.log | sed -n 's/^PASS engineer //p')
       [[ "$digest" =~ ^[A-F0-9]{64}$ ]] || exit 1
       folder=$(mktemp -d reports/engineer-XXXXXXXX)
       for file in SWPlateAssistant.dll templates.json; do
           scp -q -o BatchMode=yes "$host":$target/bin/Engineer/net48/"$file" "$folder/"
       done
       cmp offline/templates.json "$folder/templates.json"
       (cd "$folder"; printf '%s  SWPlateAssistant.dll\n' "$digest" | sha256sum -c -
        sha256sum SWPlateAssistant.dll templates.json > SHA256SUMS)
       echo "Checked staging files: $folder"
   fi ;;


 engmenu|engassembly|engcoordgap|engrepeat|engtitlesave|engtitleload|engbundle|engholes|engtemplate|engclose|engxspace|engspace|engmissingdim|engblock|engreview|engstepped|engpanel|engpartpanel|engslots|engsave|engload|review|titleblock|titlesave|titleload|fontprobe|a4auto|a4part|profilesave|profileload|precision|largepart|frompart|views|partpanel|partwindow|panel|window|partslots|missingdim|slotguard|closeslot|tripleslot|parallelslot|offsetslot|dualslot|slotmix|slots|stepcontrol|stepload|stepcancel|stepcopy|stepcoords|stepnotes|stepdrain|steppending|steppreview|stepreopen|stepexit|stepped|bores|h13|engh07part|engh07drawing|engh13part|engh13drawing|engh13change|holes|coordgap|teeslot|partteeslot|dovetail|partdovetail|deepchannel|partdeepchannel|crosschannel|partcrosschannel|layered|partlayered|layeredpair|partlayeredpair|draftonly|mixed|dense|drawing|baseline|sysclose|syscom|systest|com|test)
   capture_trial "$1" ;;
 status|remove)
   sshcmd "powershell -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File AppData\\Local\\SWOffline\\task.ps1 $1" | tee "reports/$1.log" ;;
 *) echo "usage: ./sw.sh build|engineer|engmenu|engcoordgap|engrepeat|engtitlesave|engtitleload|engbundle|engholes|engtemplate|engclose|engxspace|engspace|engmissingdim|engblock|engreview|engstepped|engpanel|engpartpanel|engslots|engsave|engload|review|titleblock|titlesave|titleload|fontprobe|a4auto|a4part|profilesave|profileload|precision|largepart|frompart|views|partpanel|partwindow|panel|window|partslots|missingdim|slotguard|closeslot|tripleslot|parallelslot|offsetslot|dualslot|slotmix|slots|stepcontrol|stepload|stepcancel|stepcopy|stepcoords|stepnotes|stepdrain|steppending|steppreview|stepreopen|stepexit|stepped|bores|h13|engh07part|engh07drawing|engh13part|engh13drawing|engh13change|holes|coordgap|teeslot|partteeslot|dovetail|partdovetail|deepchannel|partdeepchannel|crosschannel|partcrosschannel|layered|partlayered|layeredpair|partlayeredpair|draftonly|mixed|dense|drawing|baseline|sysclose|syscom|systest|com|test|status|remove"; exit 2;;
esac
exit $?
}
