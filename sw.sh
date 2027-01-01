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
if [[ ("$1" == engassembly || "$1" == engbm02pdferrordrawing || "$1" =~ ^eng(arcslot|notch|r3front|r3rear|eqbevel|difbevel|outerround|innerround|angley|anglez|raisedstep|raisedrib|raisedboss|deepchannel|crosschannel)(part|drawing)$ || "$1" =~ ^engbm02conflict(drawing)?$ || "$1" =~ ^engbm02(tap|lh|fine|depth|thin|compound|suppressed)?(part|drawing)$ || "$1" =~ ^engh(07|08|12)(part|drawing)$) && ( "$host" != win10 || -n ${SW_H13_PROFILE_SHA256:-} ) ]]; then
   echo 'Installed trial requires dedicated Win10 and factory defaults' >&2; exit 2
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
   # Validate the exact in-memory receipt checker before touching prior
   # reports, copying inputs or starting SOLIDWORKS on the guest.
   local validator
   validator=$(cat <<'PYTHON'
import json,sys,re,os
with open(sys.argv[1],encoding='utf-8-sig') as file:
    result=json.load(file)
installed_mode=re.fullmatch(r'eng(?:arcslot|notch|r3front|r3rear|eqbevel|difbevel|outerround|innerround|angley|anglez|raisedstep|raisedrib|raisedboss|deepchannel|crosschannel)(?:part|drawing)|engh(?:07|08|12|13)(?:part|drawing)|engh13change|engbm02conflict(?:drawing)?|engbm02(?:tap|lh|fine|depth|thin|compound|suppressed)?(?:part|drawing)',sys.argv[2])
def installed_delivery(data):
    trial=data.get('trial')
    if not isinstance(trial,dict):
        return False
    slot=re.fullmatch(r'eng(arcslot|notch|r3front|r3rear|eqbevel|difbevel|outerround|innerround|angley|anglez|raisedstep|raisedrib|raisedboss|deepchannel|crosschannel)(?:part|drawing)',sys.argv[2])
    site=slot[1] if slot else 'bm02' if sys.argv[2].startswith('engbm02') else sys.argv[2][3:6]
    for key in data.keys() | trial.keys():
        match=re.match(r'^(?:h|bm)[0-9]+',key,re.I)
        if match and match[0]!=site:
            return False
    expected=dict(stage='passed',entryPoint='SLDPRT',h13Bound='12',h13Views='3',h13ReviewButton='available',
                  h13ThreadFirst='H10/H11',h13ReopenedThreadFirst='H10/H11',
                  draftPair='saved',h13Delivery='SLDDRW+PDF',h13Reopened='3',h13Source='unchanged')
    digests=['h13PdfSha256','h13DrawingSha256','partHash']
    conflict=sys.argv[2] in ('engbm02conflict','engbm02conflictdrawing')
    if slot:
        sys.path.insert(0,'tests')
        if site in ('eqbevel', 'difbevel', 'outerround', 'innerround', 'angley', 'anglez', 'raisedstep', 'raisedrib', 'raisedboss', 'deepchannel', 'crosschannel'):
            from check_finish import verify_delivery
        elif site in ('r3front','r3rear'):
            from check_r3 import verify_delivery
        elif site=='notch':
            from check_notch import verify_delivery
        else:
            from check_arcslot import verify_delivery
        verify_delivery(data,sys.argv[2])
        expected={}
        digests=['partHash',site+'PdfSha256',site+'DrawingSha256']
        if sys.argv[2].endswith('drawing'):
            digests.append(site+'InputSha256')
    elif conflict:
        expected=dict(stage='passed',entryPoint='SLDPRT',bm02ConflictInput='35/30/20/M12',
                      bm02DatumPrompt='verified',bm02ConflictCode='H20',bm02ConflictSite='35/30',
                      bm02ConflictDelivery='none',bm02ConflictDocuments='1',bm02Source='unchanged')
        digests=['partHash']
        if sys.argv[2]=='engbm02conflictdrawing':
            del expected['bm02DatumPrompt']
            expected.update(entryPoint='SLDDRW',bm02ConflictDocuments='2',bm02Initial='3/0/0',
                            bm02Input='unchanged',bm02KeptX='0,35')
            digests.append('bm02InputSha256')
        if (set(trial)!=set(expected)|{'commandIds','fixtureId'}|set(digests)
                or data.get('inputPolicy')!='dedicated-win10' or 'inputChanged' in data
                or data.get('moduleBeforeLoad') is not False or 'bm02FilesVerified' in data):
            return False
    elif site!='h13':
        bm02=site=='bm02'
        lh=sys.argv[2] in ('engbm02lhpart','engbm02lhdrawing')
        fine=sys.argv[2] in ('engbm02finepart','engbm02finedrawing')
        depth=sys.argv[2] in ('engbm02depthpart','engbm02depthdrawing')
        thin=sys.argv[2] in ('engbm02thinpart','engbm02thindrawing')
        compound=sys.argv[2] in ('engbm02compoundpart','engbm02compounddrawing')
        tapped=lh or fine or depth or thin or compound or sys.argv[2] in ('engbm02tappart','engbm02tapdrawing')
        x,y,rim,marks,remaining,segments={
            'bm02':('0,35,90','0,30,150','35,30,5/90,30,6.8','D5:THRU,D6.8:THRU','0/0','1/1'),
            'h07':('0,75','0,45,90','75,45,15','D6:THRU,D10:Z10,D15:Z4','0','3'),
            'h08':('0,105','0,45,90','105,45,10','D10/D8:THRU,TAPER1:10','0','1'),
            'h12':('0,105','0,15,90','105,15,14','D8:Z14,D14:Z4,SHOULDER90,TIP118','3.596558','4')
        }[site]
        expected=dict(stage='passed',entryPoint='SLDPRT',draftPair='saved')
        fields=dict(Bound=site.upper(),Reopened='3',Source='unchanged',ReviewButton='available',
                    Formats='default',Delivery='SLDDRW+PDF',Rim=rim)
        if bm02:
            fields.update(Bound='plain-through-2',DatumPrompt='verified',SavePrompt='verified')
            if not thin and ('bm02ThinWizard' in trial or 'bm02ThinInput' in trial or 'bm02ThinThreadMm' in trial):
                return False
            if sys.argv[2] in ('engbm02suppressedpart','engbm02suppresseddrawing'):
                fields['Suppressed']='170/90/12'
            elif 'bm02Suppressed' in trial:
                return False
            if lh:
                fields.update(Bound='tap-lh-through-2',TapDesign='M10x1.5-6H-LH:15/M8x1.25-6H-RH:15',Rim='35,30,8.5/90,30,6.8')
                marks='M10-LH,M8'
            elif fine:
                fields.update(Bound='tap-fine-through-2',TapDesign='M10x1.25-6H:15/M12x1.5-6H:15',Rim='35,30,8.8/90,30,10.5')
                marks='M10X1.25,M12X1.5'
            elif depth:
                fields.update(Bound='tap-depth-2',TapDesign='M8x1.25-6H:25/M8x1.25-6H:16',
                              Rim='35,30,6.8/90,30,6.8',Reopened='4',SheetMm='420x297')
                marks,remaining,segments='M8,M8:Z16/D6.8:Z20/TIP118','0/2.957074','1/2'
            elif compound:
                fields.update(Bound='tap-compound-2',TapDesign='M6x1-6H:14/M6x1-6H:10',Rim='35,30,7/90,30,10')
                marks,segments='M6:C1X45,M6:CB10Z5','2/2'
            elif thin:
                if trial.get('bm02ThinThreadMm') not in ('10','9.999999999999998','10.000000000000002'):
                    return False
                fields.update(Bound='tap-through-2',TapDesign='M6x1-6H:10/M8x1.25-6H:10',ThinInput='M8:blind:15/15',ThinWizard='M8:blind:10/15')
                marks='M6,M8'
            elif tapped:
                fields.update(Bound='tap-through-2',TapDesign='M6x1-6H:15/M8x1.25-6H:15')
                marks='M6,M8'
            elif 'bm02TapDesign' in trial:
                return False
        digests=[site+'PdfSha256',site+'DrawingSha256','partHash']
        if trial.get(site+'SheetMm') not in ('210x297','420x297'):
            return False
        for prefix in (site+'Work',site+'Saved'):
            for suffix,value in dict(X=x,Y=y,Widths='250' if bm02 else '120',XOverrides='0',YOverrides='0',
                                     Views='4' if depth else '3',Sections='1' if depth else '0',
                                     Face='front/front' if compound else 'both/front' if depth else 'both' if bm02 else 'front',Marks=marks,References='verified',
                                     Remaining=remaining,Segments=segments).items():
                expected[prefix+suffix]=value
            if bm02:
                expected[prefix+'Threads']='2' if tapped else '0'
                expected[prefix+'Thickness']='25' if depth else '10' if thin else '15'
                for index,diameter in enumerate((r'5(?:\.0+)?',r'6\.80*')):
                    suffix='Printed'+str(index)
                    raw=trial.get(prefix+suffix)
                    pattern=re.escape(marks.split(',')[index]) if tapped else '<MOD-DIAM>'+diameter+'(?:完全)?贯穿'
                    if (not isinstance(raw,str) or not re.fullmatch(pattern,raw)
                            or raw!=trial.get('bm02Work'+suffix)):
                        return False
            for axis,count in (('X',3 if bm02 else 2),('Y',3)):
                refs=trial.get(prefix+axis+'Refs')
                if (not isinstance(refs,str) or len(refs.split('/'))!=count or
                        not all(re.fullmatch(r'[ES](?:\+[ES])*',ref) and 'E' in ref for ref in refs.split('/'))):
                    return False
        if any(k.startswith('bm02Conflict') for k in data.keys() | trial.keys()):
            return False
        forbidden=['Cut','Section','Preview','Auxiliary','Discard','Pilot','Blockers','Mismatch','Check']
        if sys.argv[2].endswith('drawing'):
            expected['entryPoint']='SLDDRW'
            fields.update(Input='unchanged',Initial='4/0/0' if bm02 else '3/0/0',KeptX=x,Repeat='unchanged')
            digests.append(site+'InputSha256')
        else:
            forbidden.extend(['Input','Initial','KeptX','Repeat','OpenLock'])
        if sys.argv[2]=='engh07drawing':
            fields.update(Delivery='SLDDRW+PDF+DWG+DXF',Formats='default/none/DWG/all')
            digests.extend(['h07DwgSha256','h07DxfSha256'])
        else:
            forbidden.extend(['Dwg','Dxf'])
        expected.update({site+k:v for k,v in fields.items()})
        rejected=tuple(site+k for k in forbidden)+('draftDiscard','deliveryBlocked')
        if (data.get('inputPolicy')!='dedicated-win10' or 'inputChanged' in data
                or data.get('moduleBeforeLoad') is not False or any(k.startswith(rejected) for k in trial)):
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
    if site=='h13':
        pin=os.environ.get('SW_H13_PROFILE_SHA256','').upper()
        identity=data.get('h13Template')
        if (not isinstance(identity,dict) or identity.get('source')!=('configured' if pin else 'factory')
                or identity.get('config')!=(pin or data['templateHash'])
                or any(not valid(identity,key,'[A-F0-9]{64}') for key in ('config','drawing','format'))
                or any(identity.get(key)!=trial.get('h13Template_'+key) for key in ('source','config','drawing','format'))):
            return False
    if not valid(data,'commandIds','[1-9][0-9]{0,4}(,[1-9][0-9]{0,4}){2}'):
        return False
    files_verified='bm02ConflictVerified' if conflict else site+'FilesVerified'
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
        or (installed_mode and not installed_delivery(result))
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
)
   python3 -c 'import sys; compile(sys.stdin.read(), "sw.sh receipt", "exec")' <<<"$validator"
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
   python3 - "$run/output.log" "$mode" "$id" "$host" <<<"$validator"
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


 engmenu|engassembly|engcoordgap|engrepeat|engtitlesave|engtitleload|engbundle|engholes|engtemplate|engclose|engxspace|engspace|engmissingdim|engblock|engreview|engstepped|engpanel|engpartpanel|engslots|engsave|engload|review|titleblock|titlesave|titleload|fontprobe|a4auto|a4part|profilesave|profileload|precision|largepart|frompart|views|partpanel|partwindow|panel|window|partslots|missingdim|slotguard|closeslot|tripleslot|parallelslot|offsetslot|dualslot|slotmix|slots|stepcontrol|stepload|stepcancel|stepcopy|stepcoords|stepnotes|stepdrain|steppending|steppreview|stepreopen|stepexit|stepped|bores|h13|engbm02conflict|engbm02conflictdrawing|engbm02part|engbm02suppressedpart|engbm02suppresseddrawing|engbm02lhpart|engbm02lhdrawing|engbm02finepart|engbm02finedrawing|engbm02depthpart|engbm02depthdrawing|engbm02thinpart|engbm02thindrawing|engbm02compoundpart|engbm02compounddrawing|engbm02pdferrordrawing|engbm02tappart|engbm02drawing|engbm02tapdrawing|engarcslotpart|engarcslotdrawing|engnotchpart|engnotchdrawing|engr3frontpart|engr3frontdrawing|engr3rearpart|engr3reardrawing|engeqbevelpart|engeqbeveldrawing|engdifbevelpart|engdifbeveldrawing|engouterroundpart|engouterrounddrawing|enginnerroundpart|enginnerrounddrawing|engangleypart|engangleydrawing|enganglezpart|enganglezdrawing|engraisedsteppart|engraisedstepdrawing|engraisedribpart|engraisedribdrawing|engraisedbosspart|engraisedbossdrawing|engdeepchannelpart|engdeepchanneldrawing|engcrosschannelpart|engcrosschanneldrawing|engh07part|engh07drawing|engh08part|engh08drawing|engh12part|engh12drawing|engh13part|engh13drawing|engh13change|holes|coordgap|teeslot|partteeslot|dovetail|partdovetail|deepchannel|partdeepchannel|crosschannel|partcrosschannel|layered|partlayered|layeredpair|partlayeredpair|draftonly|mixed|dense|drawing|baseline|sysclose|syscom|systest|com|test)
   capture_trial "$1" ;;
 status|remove)
   sshcmd "powershell -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File AppData\\Local\\SWOffline\\task.ps1 $1" | tee "reports/$1.log" ;;
 *) echo "usage: ./sw.sh build|engineer|engmenu|engcoordgap|engrepeat|engtitlesave|engtitleload|engbundle|engholes|engtemplate|engclose|engxspace|engspace|engmissingdim|engblock|engreview|engstepped|engpanel|engpartpanel|engslots|engsave|engload|review|titleblock|titlesave|titleload|fontprobe|a4auto|a4part|profilesave|profileload|precision|largepart|frompart|views|partpanel|partwindow|panel|window|partslots|missingdim|slotguard|closeslot|tripleslot|parallelslot|offsetslot|dualslot|slotmix|slots|stepcontrol|stepload|stepcancel|stepcopy|stepcoords|stepnotes|stepdrain|steppending|steppreview|stepreopen|stepexit|stepped|bores|h13|engbm02conflict|engbm02conflictdrawing|engbm02part|engbm02suppressedpart|engbm02suppresseddrawing|engbm02lhpart|engbm02lhdrawing|engbm02finepart|engbm02finedrawing|engbm02depthpart|engbm02depthdrawing|engbm02thinpart|engbm02thindrawing|engbm02compoundpart|engbm02compounddrawing|engbm02pdferrordrawing|engbm02tappart|engbm02drawing|engbm02tapdrawing|engarcslotpart|engarcslotdrawing|engnotchpart|engnotchdrawing|engr3frontpart|engr3frontdrawing|engr3rearpart|engr3reardrawing|engeqbevelpart|engeqbeveldrawing|engdifbevelpart|engdifbeveldrawing|engouterroundpart|engouterrounddrawing|enginnerroundpart|enginnerrounddrawing|engangleypart|engangleydrawing|enganglezpart|enganglezdrawing|engraisedsteppart|engraisedstepdrawing|engraisedribpart|engraisedribdrawing|engraisedbosspart|engraisedbossdrawing|engdeepchannelpart|engdeepchanneldrawing|engcrosschannelpart|engcrosschanneldrawing|engh07part|engh07drawing|engh08part|engh08drawing|engh12part|engh12drawing|engh13part|engh13drawing|engh13change|holes|coordgap|teeslot|partteeslot|dovetail|partdovetail|deepchannel|partdeepchannel|crosschannel|partcrosschannel|layered|partlayered|layeredpair|partlayeredpair|draftonly|mixed|dense|drawing|baseline|sysclose|syscom|systest|com|test|status|remove"; exit 2;;
esac
exit $?
}
