"""Synthetic contract tests only. Never use these records as CAD evidence."""
import unittest
from check_views import verify, STEP_MODES


def example(mode):
    if mode=='stepexit':
        r=example('stepped')
        del r['unloadCode']
        r.update(mode=mode,hostUnload=True,unloadedAt='2026-01-01T00:00:16+00:00')
        return r
    t=dict(stage='passed',fixtureId='a'*32,isoInitial='1',beforeDatum='unchanged',
           protected='2',draftDimensions='16',draftSource='unchanged',notesRerun='unchanged',
           sheetCount='17',sideThicknessMm='8',isoDimensions='0',positions='preserved',
           rearHidden='1',axis0='0,13,30,50,67',axis1='0,12,38,50')
    t['classified']=';'.join([
        '-27,13,Counterbore,Front,4,8,3','-10,13,Counterbore,Front,4,8,3',
        '10,13,Counterbore,Rear,4,8,3','27,13,Counterbore,Front,4,8,4',
        '-27,-13,Counterbore,Front,4,10,3','-10,-13,Through,Both,4,0,0',
        '10,-13,Blind,Front,4,0,3'])
    base='<MOD-DIAM>4THRU'
    spot='<HOLE-SPOT><MOD-DIAM>'
    for i,s in enumerate([base,'2X'+base+spot+'8<HOLE-DEPTH>3',base+'REAR'+spot+'8<HOLE-DEPTH>3',
                          base+spot+'8<HOLE-DEPTH>4',base+spot+'10<HOLE-DEPTH>3','<MOD-DIAM>4<HOLE-DEPTH>3']):
        t['note'+str(i)]=s
    if mode=='stepcoords':
        t={k:v for k,v in t.items() if not k.startswith('note')}
        t.update(note0=base,draftDimensions='11',sheetCount='12')
    if mode=='stepped':
        t['liveThicknessProxies']='0'
    if mode in ('stepped','stepreopen'):
        t['liveReopenProxies']='0'
    if mode in ("stepdrain","steppreview","stepped","stepreopen"):
        t["livePreviewProxies"]="0"
    if mode in ("stepnotes","stepdrain"):
        t["notesRerun"]="skipped"
    if mode in ('stepcoords','stepnotes','stepdrain','steppending','steppreview'):
        t.update(previewIso='1',draftDiscard='clean',delivery='absent')
    else:
        t.update(isoReopened='1',existingOutput='protected',draftPair='saved',draftReopen='16')
    if mode=='stepped':
        t.update(printScales='2,2,0.8',updatedThicknessMm='12',thicknessReread='17 clean')
    data=dict(mode=mode,trial=t,monitorsBefore=0,monitorPids=[],probeCleanup=True,status='passed',phase='done',revision='29.5.1',
              loaded=True,unloaded=True,closed=True,exitOk=True,exitRequested=True,exitCode=0,
              remaining=0,loadCode=0,unloadCode=0,beforeClose=0,beforeUnload=0,
              eventCheck='clear',remainingPids=[],observationSeconds=10,errorReport=False)
    for key,second in zip(('startedAt','trialEnded','unloadedAt','detachedAt','closeRequestedAt',
                           'observedAt','finishedAt'),(0,10,12,13,14,18,28)):
        data[key]=f'2026-01-01T00:00:{second:02d}+00:00'
    if mode=='steppending':
        del t['draftDiscard']
        t.update(notesRerun='skipped',closedDraft='retained')
        data['pendingPreserved']=True
    return data


class StepIsolation(unittest.TestCase):
    def test_installed_counterbore(self):
        from check_engineer import verify_product
        data=example('stepped')
        mode='engstepped'
        data.update(mode=mode,engineerHash='A'*64,probeHash='B'*64,installModule=True,
                    preloaded=False,monitorCorePercent=1,commandIds='51,52,53')
        t=data['trial']
        t.update(commandIds=data['commandIds'],entryPoint='SLDDRW')
        verify_product(data,mode,'A'*64)
        for field,value in [('entryPoint','SLDPRT'),('rearHidden','0'),('protected','1'),
                            ('note6',t['note0']),('note2',t['note1']),('updatedThicknessMm','8'),
                            ('positions','changed'),('notesRerun','added'),('thicknessReread','16 clean')]:
            with self.subTest(field=field),self.assertRaises(ValueError):
                verify_product(dict(data,trial={**t,field:value}),mode,'A'*64)
        with self.assertRaises(ValueError):
            verify_product(dict(data,mode='stepped'),mode,'A'*64)
        with self.assertRaises(ValueError):
            verify_product(data,mode,'C'*64)

    def test_each_stage_has_distinct_evidence(self):
        for mode in STEP_MODES:
            data=example(mode)
            verify(data,mode)
            for other in set(STEP_MODES)-{mode}:
                with self.subTest(mode=mode,other=other), self.assertRaises(ValueError):
                    verify(dict(data,mode=other),other)
            for key,bad in [('timeout',{}),('exitCode',None),('eventCheck','fault'),
                            ('remainingPids',[312]),('beforeUnload',1),('beforeClose',1)]:
                with self.subTest(mode=mode,key=key), self.assertRaises(ValueError):
                    verify({**data,key:bad},mode)

    def test_unconfirmed_outputs_or_missing_proofs(self):
        for mode,key,value in [('stepdrain','livePreviewProxies','1'),('steppreview','livePreviewProxies','1'),('stepcoords','note1','extra'),('steppreview','draftPair','saved'),('steppreview','delivery','exported'),
                               ('stepreopen','draftReopen','0'),('stepreopen','updatedThicknessMm','12'),
                               ('stepped','updatedThicknessMm','8'),('stepped','thicknessReread','16 clean')]:
            record=example(mode)
            record['trial'][key]=value
            with self.subTest(mode=mode,key=key), self.assertRaises(ValueError):
                verify(record,mode)

    def test_control_reports_do_not_substitute_for_each_other(self):
        loaded=example('stepped')
        loaded['mode']='stepload'
        loaded['trial']={k:loaded['trial'][k] for k in
                         ('classified','stage','fixtureId','isoInitial','protected')}
        loaded['trial'].update(seedOnly='three views, no command',sheetMm='420x297',reload='0')
        external={k:v for k,v in loaded.items() if k not in ('loadCode','unloadCode','unloadedAt')}
        external.update(mode='stepcontrol',loaded=False,unloaded=False,controlNoCallbacks=True)
        for record,other in [(loaded,external),(external,loaded)]:
            mode=record['mode']
            verify(record,mode)
            with self.assertRaises(ValueError):
                verify(dict(other,mode=mode),mode)
            with self.assertRaises(ValueError):
                verify(dict(record,trial=dict(record['trial'],draftDimensions='16')),mode)
        for changes in [dict(loadCode=0),dict(entry='entered'),dict(controlNoCallbacks=False)]:
            with self.assertRaises(ValueError):
                verify({**external,**changes},'stepcontrol')

    def test_cancel_requires_untouched_source_and_no_preview(self):
        report=example('stepped')
        report['mode']='stepcancel'
        t=report['trial']={k:report['trial'][k] for k in
                           ('classified','stage','fixtureId','isoInitial','protected')}
        t.update(cancelOnly='no copy or export',beforeDatum='unchanged',sheetMm='420x297',reload='0')
        verify(report,'stepcancel')
        for changes in [dict(beforeDatum='edited'),dict(seedOnly='three views, no command'),
                        dict(cancelOnly=''),dict(draftDimensions='16'),dict(delivery='saved')]:
            with self.assertRaises(ValueError):
                verify(dict(report,trial=dict(t,**changes)),'stepcancel')
        report['mode']='stepcopy'
        with self.assertRaises(ValueError):
            verify(report,'stepcopy')
        del t['cancelOnly']
        t['copyOnly']='opened unchanged and removed'
        verify(report,'stepcopy')
        with self.assertRaises(ValueError):
            verify(dict(report,mode='stepcancel'),'stepcancel')

    def test_series_rejects_stale_or_mixed_evidence(self):
        from check_step_series import MODES, check
        records=[]
        for i,mode in enumerate(MODES,1):
            r=example(mode)
            r.update(probeHash='a'*64,runId=str(i)*32)
            r['trial']['fixtureId']=str(i)*32
            for k in r:
                if k.endswith('At') or k=='trialEnded':
                    r[k]=r[k][:8]+f'{i:02}'+r[k][10:]
            records.append(r)
        check(records)
        for k in ('monitorPids','monitorsBefore','probeCleanup'):
            with self.assertRaises(ValueError):
                check(records[:-1]+[{key:v for key,v in records[-1].items() if key!=k}])
        for change in (dict(monitorsBefore=False),dict(monitorsBefore=1),dict(monitorPids=[33]),
                       dict(probeCleanup=False),dict(probeHash='b'*64),dict(runId='1'*32),
                       dict(startedAt=records[0]['startedAt']),
                       dict(trial=dict(records[-1]['trial'],fixtureId='1'*32))):
            with self.assertRaises(ValueError):
                check(records[:-1]+[dict(records[-1],**change)])

    def test_reopened_sheet_lifetime(self):
        for mode in ('stepreopen','stepped'):
            for key in ('livePreviewProxies','liveReopenProxies','liveThicknessProxies'):
                if key=='liveThicknessProxies' and mode!='stepped':
                    continue
                report=example(mode)
                del report['trial'][key]
                with self.assertRaises(ValueError):
                    verify(report,mode)
                report['trial'][key]='1'
                with self.assertRaises(ValueError):
                    verify(report,mode)

    def test_disconnect_must_follow_close_request_in_host_mode(self):
        report=example('stepexit')
        verify(report,'stepexit')
        for change in (dict(hostUnload=False),dict(unloadCode=0),
                       dict(unloadedAt=report['trialEnded']),dict(unloadedAt=report['finishedAt'])):
            with self.assertRaises(ValueError):
                verify(dict(report,**change),'stepexit')

class InstalledStepProjection(unittest.TestCase):
    def test_side_walls(self):
        from check_installed_step import check_projection
        for n,left in [(8,345),(12,337)]:
            solid=[((x,55),(x,155)) for x in (left,361)]
            solid.extend(((left,y),(361,y)) for y in (55,155))
            dashed=[((left,y),(361,y)) for y in (75,83,127,135)]
            for y in (71,87):
                dashed.extend([((left,y),(left+8,y)),((355,y),(361,y))])
            for x in (left+6,left+8,355):
                dashed.append(((x,71),(x,87)))
            dashed.extend(((left,y),(left+6,y)) for y in (121,141))
            dashed.append(((left+6,121),(left+6,141)))
            check_projection(solid,dashed,n)
            for invalid in [[],dashed[:-1],dashed+[ ((left,71),(361,71)) ]]:
                with self.assertRaises(ValueError):
                    check_projection(solid,invalid,n)
            with self.assertRaises(ValueError):
                check_projection(solid,dashed,20-n)
