"""Require evidence from the installed product, independent of probe marker files."""
from datetime import datetime
import hashlib
import json
import re
from pathlib import Path
from check_drawing import require
from check_r3 import R3_MODES
from check_finish import FINISH_MODES, FINISH_SITES

BM02_POSITIVES=('engbm02part','engbm02lhpart','engbm02lhdrawing','engbm02finepart','engbm02finedrawing','engbm02depthpart','engbm02depthdrawing','engbm02thinpart','engbm02thindrawing','engbm02compoundpart','engbm02compounddrawing','engbm02tappart','engbm02drawing','engbm02tapdrawing',
                'engbm02suppressedpart','engbm02suppresseddrawing')
BM02_CONFLICTS=('engbm02conflict','engbm02conflictdrawing')
NOTCHES=("engnotchpart","engnotchdrawing")
ARC_SLOTS=('engarcslotpart','engarcslotdrawing')
SINGLE_BORES=('engh07part','engh07drawing','engh08part','engh08drawing','engh12part','engh12drawing')


def verify_product(data,mode,digest):
    direct=mode in ('engsave','engload')
    if mode not in FINISH_MODES:
        require(not any(k.lower().startswith(FINISH_SITES) for row in (data,data['trial']) for k in row),
                'unexpected finish evidence')
    if mode not in BM02_CONFLICTS:
        require(not any(k.lower().startswith('bm02conflict') for row in (data,data['trial']) for k in row),
                'unexpected BM-02 conflict evidence')
    require((direct or mode in ('engmenu','engcoordgap','engrepeat','engtitlesave','engtitleload','engbundle','engholes','engassembly',*ARC_SLOTS,*NOTCHES,*R3_MODES,*FINISH_MODES,*BM02_CONFLICTS,*BM02_POSITIVES,*SINGLE_BORES,'engh13part','engh13drawing','engh13change','engclose','engslots','engtemplate','engxspace','engspace','engmissingdim','engblock','engreview','engstepped','engpanel','engpartpanel')) and data['mode']==mode and
            data['status']=='passed' and data['phase']=='done' and data['revision']=='29.5.1','product session')
    require(re.fullmatch('[A-F0-9]{64}',digest) and data['engineerHash']==digest and
            digest!=data['probeHash'],'installed assembly')
    for key in ('loaded','exitRequested','closed','exitOk','probeCleanup'):
        require(data[key] is True,key)
    # The menu-only session can immediately follow an exit with the product
    # still loaded. Drawing sessions after explicit unload must load afresh.
    require(data.get('installModule') is True and type(data.get('preloaded')) is bool and
            type(data['loadCode']) is int and data['loadCode']==(2 if data['preloaded'] else 0),
            'installed module origin')
    if not direct and mode!='engmenu':
        require(not data['preloaded'],'explicit drawing load')
    for key in ('beforeUnload','beforeClose','remaining','exitCode'):
        require(type(data[key]) is int and data[key]==0,key)
    require(type(data['monitorCorePercent']) in (int,float) and 0<=data['monitorCorePercent']<50 and
            data['monitorsBefore']==0 and 'timeout' not in data,'performance monitor')
    require(data['errorReport'] is False and data['eventCheck']=='clear' and not data.get('faults')
            and data['remainingPids']==data['monitorPids']==[] and data['observationSeconds']>=10,'exit evidence')
    trial=data['trial']
    require(trial.get('stage')=='passed' and trial.get('commandIds')==data['commandIds'],'menu identity')
    ids=data['commandIds'].split(',')
    require(len(ids)==3 and all(re.fullmatch('[1-9][0-9]{0,4}',i) and int(i)<=65535 for i in ids) and len(set(ids))==3,'menu commands')
    if direct:
        require(data.get('hostUnload') is True and data['unloaded'] is False and
                'unloadCode' not in data and data.get('commandsAtClose')==data['commandIds'],'still loaded at exit')
        require(trial['settings']==('saved' if mode=='engsave' else 'reopened') and trial['savedDefault']=='GB-A4'
                and re.fullmatch('[0-9A-F]{64}',data['profileHash']),'installed profile')
        times=[datetime.fromisoformat(data[k]) for k in ('startedAt','trialEnded','detachedAt','closeRequestedAt','observedAt','finishedAt')]
        require(all(t.tzinfo is not None for t in times) and times==sorted(times),'exit timeline')
        return
    require(data['unloaded'] is True and type(data['unloadCode']) is int and data['unloadCode']==0,'explicit unload')
    if mode=='engmenu':
        require(trial['settings']=='opened-cancelled','settings')
    elif mode in ('engtitlesave','engtitleload'):
        require(re.fullmatch('[a-f0-9]{32}',data.get('profileId','')) and
                trial.get('fixtureId')==data['profileId'] and
                re.fullmatch('[A-F0-9]{64}',data.get('profileHash','')),'title profile')
        require(trial.get('titleProfile')=='opened-cancelled' and
                trial.get('titleCleanup')=='archived','temporary profile not restored')
        if mode=='engtitlesave':
            from check_holes import check
            check(data,mode)
            require(trial.get('persisted')=='testPartOnly','model update')
        else:
            for key,value in dict(titleRestart='bothLinked',sheetCount='19',titleFiles='unchanged',
                                  loadWarning='0',titleMenu='reviewed').items():
                require(trial.get(key)==value,key)
    elif mode=='engcoordgap':
        from check_coordgap import verify
        verify(data,mode)
    elif mode=='engrepeat':
        require(re.fullmatch('[a-f0-9]{32}',trial.get('fixtureId','')),'repeat fixture')
        for key,value in dict(manualShiftMm='-6',fullRepeat='19-preserved-cancelled',
                              repairInput='18-without-6x3',firstDelivery='unchanged',
                              draftDimensions='18',draftPair='saved',draftReopen='18',
                              draftSource='unchanged',notesRerun='unchanged',sheetCount='19',
                              positions='preserved',existingOutput='protected',sideThicknessMm='8',
                              isoReopened='1').items():
            require(trial.get(key)==value,key)
    elif mode=='engbundle':
        require(data.get('bundleHash')=='ED6756D6C2411A2409F324389F8C04E56538A07FA944C9A1C2DB8700715873DE',
                'D01 review archive')
        require(re.fullmatch('[a-f0-9]{32}',data.get('runId','')) and trial.get('fixtureId')==data['runId'],
                'fresh extraction')
        expected=dict(slotRefs='3',savedRefs='3',bundleSources='3-unchanged',
                      slot_draftDimensions='14',slot_draftDiscard='clean',slot_draftSource='unchanged',
                      deliveryBlocked='D01-middle',missingReview='D01-no-target',
                      draftSource='unchanged',draftDimensions='18',draftDiscard='clean',
                      draftPair='saved',draftReopen='18',styleDimensions='19',sideThicknessMm='8',
                      isoReopened='1',positions='preserved',holeScales='2/2/0.8',
                      slotWarnings='0',partWarnings='0',savedWarnings='0')
        for key,value in expected.items():
            require(trial.get(key)==value,key)
    elif mode=='engtemplate':
        require(data.get('templateSourceOnly') is True,'template cleanup')
        require(re.fullmatch('[0-9a-f]{32}',trial.get('fixtureId','')),'template fixture')
        for key,value in dict(entryPoint='SLDPRT',beforeDatum='unchanged',missingDrawing='blocked',
                              missingFormat='blocked',sheetMismatch='blocked',missingProperty='blocked',
                              titleOverflow='blocked',templateRetry='default-cancelled',draftSource='unchanged').items():
            require(trial.get(key)==value,key)
    elif mode in ('engspace','engxspace'):
        require(data.get('reviewSourceOnly') is True,'no-space after exit')
        require(re.fullmatch('[0-9a-f]{32}',trial.get('fixtureId','')),'no-space fixture')
        for key,value in dict(entryPoint='SLDDRW',beforeDatum='unchanged',spaceMm='6',spaceActive='source',
                              spaceHint='X' if mode=='engxspace' else 'S17',
                              deliveryBlocked='X-ordinate' if mode=='engxspace' else 'S17-parallel',draftSource='unchanged',retry='cancelled').items():
            require(trial.get(key)==value,key)
    elif mode=='engmissingdim':
        from check_slots import verify_missing
        require(trial.get('entryPoint')=='SLDDRW','existing drawing')
        verify_missing(data)
    elif mode=='engblock':
        require(data.get('reviewSourceOnly') is True,'preview after exit')
        require(re.fullmatch('[0-9a-f]{32}',trial.get('fixtureId','')),'preview fixture')
        for key,value in dict(entryPoint='SLDDRW',beforeDatum='unchanged',draftDimensions='14',
                              deliveryBlocked='S16',located='middle-right',deliveryRestored='yes',
                              draftDiscard='clean',draftSource='unchanged').items():
            require(trial.get(key)==value,key)
    elif mode=='engreview':
        require(data.get('reviewSourceOnly') is True,'review after exit')
        for key,value in dict(entryPoint='SLDDRW',collisions='5',dismiss='unchanged',
                              selected='2',pair='matched',distinctPairs='5',pairsMm='20-25,25-30,30-35,35-40,40-45',readonly='yes',
                              drawingBytes='unchanged',noExport='true').items():
            require(trial.get(key)==value,key)
        require(re.fullmatch('[0-9a-f]{32}',trial.get('fixtureId','')),'review fixture')
    elif mode=='engassembly':
        require(data.get('inputPolicy')=='dedicated-win10' and data.get('moduleBeforeLoad') is False
                and data.get('closeMethod')=='WM_CLOSE','assembly desktop')
        for key,value in dict(entryPoint='SLDASM',assemblyCancel='clean',assemblySelected='1/2',
                              assemblyUnique='1',assemblyExport='PDF',assemblyReturn='active',
                              assemblyProperties='verified',assemblySource='unchanged',
                              assemblyProfile='archived',assemblyLeaf='demo-Plate-复核',h07WorkSections='0',h07WorkViews='3').items():
            require(trial.get(key)==value,key)
        require(re.fullmatch('[a-f0-9]{32}',trial.get('fixtureId','')),'assembly fixture')
        hashes=[trial.get(k,'') for k in ('partHash','assemblyHash','assemblyPdfSha256','assemblyProfileSha256')]
        require(len(set(hashes))==4 and all(re.fullmatch('[a-f0-9]{64}',v) for v in hashes),'assembly files')
    elif mode in BM02_CONFLICTS:
        from check_bm02_conflict import verify_conflict
        verify_conflict(data)
    elif mode in BM02_POSITIVES:
        from check_installed_bm02 import verify_delivery
        verify_delivery(data,mode)
    elif mode in FINISH_MODES:
        from check_finish import verify_delivery
        verify_delivery(data,mode)
    elif mode in R3_MODES:
        from check_r3 import verify_delivery
        verify_delivery(data,mode)
    elif mode in NOTCHES:
        from check_notch import verify_delivery
        verify_delivery(data,mode)
    elif mode in ARC_SLOTS:
        from check_arcslot import verify_delivery
        verify_delivery(data,mode)
    elif mode in SINGLE_BORES:
        from check_installed_h07 import verify_delivery
        verify_delivery(data,mode)
    elif mode=='engh13change':
        from check_h13_change import verify_change
        verify_change(data)
    elif mode in ('engh13part','engh13drawing'):
        from check_installed_h13 import verify_delivery
        verify_delivery(data,mode)
    elif mode=='engholes':
        for key,value in dict(sideGuard='V17',sideSource='unchanged',sideDelivery='no-copy-or-export',
                              coordinateViews='16+1+0',coordinateGuard='H21',
                              coordinateDiscard='original-active-no-export').items():
            require(trial.get(key)==value,key)
        require(trial['reviewMenu']=='opened-closed' and trial.get('countReview')=='H10 7 readonly'
                and trial.get('missingReviewAll')=='H42 7 readonly','review')
    elif mode=='engstepped':
        from check_views import verify
        verify(data,mode)
    elif mode in ('engclose','engpanel'):
        require(trial.get('entryPoint')=='SLDDRW','existing drawing')
    else:
        require(trial['entryPoint']=='SLDPRT','part')


def verify_restart(saved,loaded,digest):
    verify_product(saved,'engsave',digest)
    verify_product(loaded,'engload',digest)
    require(re.fullmatch('[a-f0-9]{32}',saved['runId']) and loaded['saveRun']==saved['runId']!=loaded['runId']
            and loaded['profileHash']==saved['profileHash'] and loaded['probeHash']==saved['probeHash']
            and datetime.fromisoformat(saved['finishedAt'])<=datetime.fromisoformat(loaded['startedAt']),'restart lineage')


if __name__=='__main__':
    import sys
    mode=sys.argv[1]
    root=Path(__file__).resolve().parents[1]/'reports'
    report=json.loads((root/(mode+'.log')).read_text(encoding='utf-8-sig'))
    digest=hashlib.sha256((Path(sys.argv[2])/'SWPlateAssistant.dll').read_bytes()).hexdigest().upper()
    if mode=='engload':
        verify_restart(json.loads((root/'engsave.log').read_bytes()),report,digest)
    else:
        verify_product(report,mode,digest)
    print('PASS installed commands and clean exit',mode)
