"""Exercise the host controller with a fake SSH command and no network."""
from pathlib import Path
import json
import os
import shutil
import subprocess
import tempfile
import unittest


class Capture(unittest.TestCase):
    def setUp(self):
        temp=tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root=Path(temp.name)
        shutil.copy2(Path(__file__).resolve().parents[1]/'sw.sh',self.root)
        fake=self.root/'ssh'
        fake.write_text("""#!/usr/bin/env python3
import json,os,sys
case=os.environ['CASE']
if case=='edit':
    with open('sw.sh','a') as f:
        f.write('\\nexit 77\\n')
    case='{}'
if case=='interrupt':
    print('{"phase":"drawing"')
    raise SystemExit(255)
r=dict(runId=sys.argv[-1].split()[-1],mode='mixed',phase='done',status='passed',
       monitorsBefore=0,monitorPids=[],probeCleanup=True,exitOk=True,exitRequested=True,exitCode=0,closed=True,remaining=0,remainingPids=[],
       monitorCorePercent=1.2,errorReport=False,eventCheck='clear',observationSeconds=10)
r.update(json.loads(case))
print(json.dumps(r))
""")
        fake.chmod(0o700)
        self.reports=self.root/'reports'
        self.reports.mkdir()
        self.latest=self.reports/'mixed.log'
        self.previous=b'previous evidence\r\n'
        self.latest.write_bytes(self.previous)

    def sample(self,case,mode='mixed'):
        env=dict(os.environ,CASE=case,PATH=str(self.root)+os.pathsep+os.environ['PATH'])
        return subprocess.run(['./sw.sh',mode],cwd=self.root,env=env,capture_output=True)

    def test_dedicated_desktop_scope(self):
        from unittest.mock import patch
        row=dict(mode="sysclose",closeMethod="SC_CLOSE",loaded=False,inputPolicy="dedicated-win10")
        with patch.dict(os.environ,SW_TEST_HOST="win10"):
            self.assertEqual(self.sample(json.dumps(row),"sysclose").returncode,0)
            for change in (dict(inputChanged=False),dict(inputChanged=True),dict(exitRequested=False),
                           dict(remaining=1),dict(errorReport=True),dict(inputPolicy="unknown")):
                self.assertNotEqual(self.sample(json.dumps(dict(row,**change)),"sysclose").returncode,0)
        with patch.dict(os.environ,SW_TEST_HOST="other"):
            self.assertNotEqual(self.sample(json.dumps(row),"sysclose").returncode,0)

    def test_publish_only_matching_success(self):
        result=self.sample('{}')
        self.assertEqual(result.returncode,0,result.stderr)
        out,=(self.reports/'runs').glob('mixed-*/output.log')
        self.assertEqual(self.latest.read_bytes(),out.read_bytes())
        self.assertEqual(out.parent.name,'mixed-'+json.loads(out.read_bytes())['runId'])
        self.assertEqual((out.parent/'previous.log').read_bytes(),self.previous)

    def test_invalid_receipt_checker_rejected_before_dispatch(self):
        path=self.root/'sw.sh'
        script=path.read_text()
        path.write_text(script.replace('def installed_delivery(data):','def installed_delivery(data)'))
        result=self.sample('{}')
        self.assertNotEqual(result.returncode,0)
        self.assertIn(b'SyntaxError',result.stderr)
        self.assertEqual(self.latest.read_bytes(),self.previous)
        self.assertFalse(list((self.reports/'runs').glob('mixed-*')))

    def test_controller_does_not_execute_appended_revision(self):
        result=self.sample('edit')
        self.assertEqual(result.returncode,0,result.stderr)
        self.assertEqual(json.loads(self.latest.read_bytes())['status'],'passed')
        self.assertTrue((self.root/'sw.sh').read_text().endswith('exit 77\n'))

    def test_interrupted_ssh(self):
        result=self.sample('interrupt')
        self.assertEqual(result.returncode,255)
        self.assertFalse(self.latest.exists())
        out,=(self.reports/'runs').glob('mixed-*/output.log')
        self.assertIn(b'drawing',out.read_bytes())
        self.assertEqual((out.parent/'previous.log').read_bytes(),self.previous)

    def test_stale_or_bad_report(self):
        for change in [dict(runId='a'*32),dict(mode='test'),dict(phase='drawing'),
                       dict(status='failed'),dict(eventCheck='unavailable'),dict(exitCode=False),
                       dict(monitorCorePercent=None),dict(monitorCorePercent=True),
                       dict(monitorCorePercent=-1),dict(monitorCorePercent=50),
                       dict(remainingPids=[312]),dict(timeout={}),dict(probeCleanup=False),dict(monitorPids=[11]),dict(monitorsBefore=1),dict(errorReport=True)]:
            with self.subTest(change=change):
                self.assertNotEqual(self.sample(json.dumps(change)).returncode,0)
                self.assertFalse(self.latest.exists())

    def test_control_exit_paths_are_distinct(self):
        for mode,method in [('baseline','WM_CLOSE'),('sysclose','SC_CLOSE')]:
            report=dict(mode=mode,closeMethod=method,inputChanged=False,loaded=False)
            good=self.sample(json.dumps(report),mode)
            self.assertEqual(good.returncode,0,good.stderr)
            other='WM_CLOSE' if method=='SC_CLOSE' else 'SC_CLOSE'
            for change in (dict(closeMethod=other),dict(inputChanged=True),
                           dict(inputChanged=None),dict(loaded=True),dict(loaded=None)):
                with self.subTest(mode=mode,change=change):
                    bad=self.sample(json.dumps(dict(report,**change)),mode)
                    self.assertNotEqual(bad.returncode,0)
                    self.assertFalse((self.reports/(mode+'.log')).exists())

    def test_retired_preview_cannot_dispatch(self):
        from unittest.mock import patch
        with patch.dict(os.environ,SW_TEST_HOST="win10"):
            self.assertEqual(self.sample('interrupt','h13part').returncode,2)
        with patch.dict(os.environ,SW_TEST_HOST="other"):
            self.assertEqual(self.sample('interrupt','engh13part').returncode,2)
            self.assertEqual(self.sample('interrupt','engh13drawing').returncode,2)
        self.assertFalse(list(self.reports.rglob('*h13part*')))
        self.assertFalse(list(self.reports.rglob('*h13drawing*')))
        folder=Path(__file__).resolve().parents[1]/'offline'
        for name in ('task.ps1','desktop.ps1'):
            lines=(folder/name).read_text().splitlines()
            self.assertFalse(any("'h13part'" in line for line in lines))
            for mode in ("'engh13part'","'engh13drawing'"):
                self.assertIn(mode,lines[0])
                self.assertIn(mode,next(line for line in lines if line.startswith('$engineer=')))
            for line in lines:
                if ('SWPLATE_TEST_PROFILE=' in line or '$Action -in' in line and "'systest'" in line
                        or line.startswith('$systemClose=')):
                    self.assertNotIn("'engh13part'",line)
                    self.assertNotIn("'engh13drawing'",line)
                self.assertNotIn('SWPLATE_H13_TRACE=',line)

    def single_bore_report(self,site,drawing=False):
        x,y,rim,marks,remaining,segments={
            'h07':('0,75','0,45,90','75,45,15','D6:THRU,D10:Z10,D15:Z4','0','3'),
            'h08':('0,105','0,45,90','105,45,10','D10/D8:THRU,TAPER1:10','0','1'),
            'h12':('0,105','0,15,90','105,15,14','D8:Z14,D14:Z4,SHOULDER90,TIP118','3.596558','4')
        }[site]
        mode='eng'+site+('drawing' if drawing else 'part')
        trial=dict(stage='passed',entryPoint='SLDDRW' if drawing else 'SLDPRT',draftPair='saved',
                   partHash='c'*64,commandIds='1,2,3',fixtureId='a'*32)
        fields=dict(Bound=site.upper(),Reopened='3',Source='unchanged',ReviewButton='available',
                    Formats='default',Delivery='SLDDRW+PDF',Rim=rim,SheetMm='420x297',
                    PdfSha256='a'*64,DrawingSha256='b'*64)
        if drawing:
            fields.update(Input='unchanged',InputSha256='d'*64,Initial='3/0/0',KeptX=x,Repeat='unchanged')
            if site=='h07':
                fields.update(Formats='default/none/DWG/all',Delivery='SLDDRW+PDF+DWG+DXF',
                              DwgSha256='e'*64,DxfSha256='f'*64)
        trial.update({site+k:v for k,v in fields.items()})
        for prefix in (site+'Work',site+'Saved'):
            trial.update({prefix+k:v for k,v in dict(X=x,Y=y,Widths='120',
                XOverrides='0',YOverrides='0',XRefs='E/E+E',YRefs='E/E+S/E+E',
                Views='3',Sections='0',Face='front',Remaining=remaining,Segments=segments,
                Marks=marks,References='verified').items()})
        report=dict(mode=mode,trial=trial,revision='29.5.1',closeMethod='WM_CLOSE',commandIds='1,2,3',
                    preloaded=False,loaded=True,unloaded=True,installModule=True,engineerHash='A'*64,
                    templateHash='B'*64,probeHash='C'*64,loadCode=0,unloadCode=0,
                    beforeUnload=0,beforeClose=0,detachedAt='2026-12-31T00:01:00Z',
                    inputPolicy='dedicated-win10',moduleBeforeLoad=False)
        report[site+'FilesVerified']=True
        return report

    def test_bm02_conflict_only(self):
        from unittest.mock import patch
        mode='engbm02conflict'
        data=self.single_bore_report('h08')
        del data['h08FilesVerified']
        t={k:v for k,v in data['trial'].items() if not k.startswith('h08') and k!='draftPair'}
        t.update(bm02ConflictInput='35/30/20/M12',bm02DatumPrompt='verified',bm02ConflictCode='H20',
                 bm02ConflictSite='35/30',bm02ConflictDelivery='none',bm02ConflictDocuments='1',bm02Source='unchanged')
        data.update(mode=mode,trial=t,bm02ConflictVerified=True)
        def run(**changes):
            return self.sample(json.dumps(dict(data,**changes)),mode).returncode
        with patch.dict(os.environ,SW_TEST_HOST='win10',SW_H13_PROFILE_SHA256=''):
            self.assertEqual(run(),0)
            for k,v in dict(bm02ConflictSite='30/35',bm02ConflictCode='H10',bm02Source='changed',draftPair='saved',
                            bm02ConflictDelivery='PDF',bm02ConflictDocuments='0',bm02Delivery='SLDDRW+PDF').items():
                self.assertNotEqual(run(trial=dict(t,**{k:v})),0)
            self.assertNotEqual(run(bm02ConflictVerified=1),0)
            self.assertNotEqual(run(bm02FilesVerified=True),0)
            self.assertNotEqual(run(moduleBeforeLoad=True),0)

            mode='engbm02conflictdrawing'
            drawing=dict(t,entryPoint='SLDDRW',bm02ConflictDocuments='2',bm02Initial='3/0/0',
                         bm02KeptX='0,35',bm02Input='unchanged',bm02InputSha256='d'*64)
            del drawing['bm02DatumPrompt']
            data.update(mode=mode,trial=drawing)
            self.assertEqual(run(),0)
            for k,v in dict(bm02Initial='4/0/0',bm02KeptX='0,90',bm02Input='changed',
                            bm02InputSha256=drawing['partHash'],bm02ConflictDocuments='1',
                            bm02DatumPrompt='verified').items():
                self.assertNotEqual(run(trial={**drawing,k:v}),0,k)

    def test_bm02_plain_installed_part_only(self):
        from unittest.mock import patch
        mode='engbm02part'
        source=self.single_bore_report('h08')
        del source['h08FilesVerified']
        t={k:v for k,v in source['trial'].items() if not k.startswith('h08')}
        t.update(bm02Bound='plain-through-2',bm02Reopened='3',bm02Source='unchanged',
                 bm02ReviewButton='available',bm02Formats='default',bm02Delivery='SLDDRW+PDF',
                 bm02Rim='35,30,5/90,30,6.8',bm02SheetMm='420x297',bm02PdfSha256='a'*64,
                 bm02DrawingSha256='b'*64,bm02DatumPrompt='verified',bm02SavePrompt='verified')
        for p in ('bm02Work','bm02Saved'):
            t.update({p+k:v for k,v in dict(X='0,35,90',Y='0,30,150',Widths='250',
                XOverrides='0',YOverrides='0',XRefs='E/E+S/E+S',YRefs='E/E+S/E+E',
                Views='3',Sections='0',Face='both',Remaining='0/0',Segments='1/1',
                Marks='D5:THRU,D6.8:THRU',References='verified',Threads='0',Thickness='15',
                Printed0='<MOD-DIAM>5贯穿',Printed1='<MOD-DIAM>6.80贯穿').items()})
        report=dict(source,mode=mode,trial=t,bm02FilesVerified=True)
        def run(**change):
            return self.sample(json.dumps(dict(report,**change)),mode).returncode
        with patch.dict(os.environ,SW_TEST_HOST='win10',SW_H13_PROFILE_SHA256=''):
            self.assertEqual(run(),0)
            for key,value in dict(bm02WorkPrinted0='M6',bm02SavedPrinted1='<MOD-DIAM>6.81贯穿',
                                  bm02SavedThreads='1',bm02SavedThickness='20',bm02WorkXRefs='E/E',
                                  bm02Mismatch='wrong',h07Bound='H07',bm03Bound='extra').items():
                self.assertNotEqual(run(trial={**t,key:value}),0,key)
            self.assertNotEqual(run(bm02FilesVerified=False),0)
            self.assertNotEqual(run(inputChanged=False),0)
            with patch.dict(os.environ,SW_TEST_HOST='other'):
                self.assertEqual(run(),2)
            with patch.dict(os.environ,SW_H13_PROFILE_SHA256='A'*64):
                self.assertEqual(run(),2)

        # Same two bores. Only the independent wizard-backed run may
        # contain thread design and replace both plain callouts.
        tap=dict(t,bm02Bound='tap-through-2',bm02TapDesign='M6x1-6H:15/M8x1.25-6H:15')
        for prefix in ('bm02Work','bm02Saved'):
            tap.update({prefix+k:v for k,v in dict(Threads='2',Marks='M6,M8',
                        Printed0='M6',Printed1='M8').items()})
        with patch.dict(os.environ,SW_TEST_HOST='win10',SW_H13_PROFILE_SHA256=''):
            self.assertNotEqual(run(trial=tap),0)
            self.assertNotEqual(run(trial=dict(t,bm02TapDesign=tap['bm02TapDesign'])),0)
            mode='engbm02tappart'
            report.update(mode=mode,trial=tap)
            self.assertEqual(run(),0)
            self.assertNotEqual(run(trial=t),0)
            for key,value in dict(bm02WorkPrinted0='M8',bm02SavedPrinted1='M8贯穿',
                                  bm02SavedThreads='0',bm02WorkMarks='M8,M6',
                                  bm02Bound='plain-through-2',bm02TapDesign='M6/M8').items():
                self.assertNotEqual(run(trial={**tap,key:value}),0,key)
            with patch.dict(os.environ,SW_TEST_HOST='other'):
                self.assertEqual(run(),2)
            with patch.dict(os.environ,SW_H13_PROFILE_SHA256='A'*64):
                self.assertEqual(run(),2)

            # The same M6,M8 marks must not let ordinary through Wizards
            # stand in for the blind-Wizard breakthrough on 10 mm stock.
            thin=dict(tap,bm02ThinThreadMm='10.000000000000002',bm02ThinInput='M8:blind:15/15',bm02ThinWizard='M8:blind:10/15',bm02TapDesign='M6x1-6H:10/M8x1.25-6H:10',
                      bm02WorkThickness='10',bm02SavedThickness='10')
            self.assertNotEqual(run(trial=dict(tap,bm02ThinWizard=thin['bm02ThinWizard'])),0)
            mode='engbm02thinpart'
            report.update(mode=mode,trial=thin)
            self.assertEqual(run(),0)
            self.assertNotEqual(run(trial=tap),0)
            self.assertNotEqual(run(trial={k:v for k,v in thin.items() if k!='bm02ThinWizard'}),0)
            for key,value in dict(bm02ThinThreadMm='9.99999999',bm02ThinInput='M8:blind:10/15',bm02ThinWizard='M8:blind:8/15',bm02TapDesign='M6x1-6H:10/M8x1.25-6H:15',
                                  bm02SavedPrinted1='M8:Z15',bm02WorkThickness='15',bm02SavedThickness='15',
                                  bm02WorkRemaining='0/1',bm02SavedFace='both/front').items():
                self.assertNotEqual(run(trial={**thin,key:value}),0,key)
            with patch.dict(os.environ,SW_TEST_HOST='other'):
                self.assertEqual(run(),2)
            with patch.dict(os.environ,SW_H13_PROFILE_SHA256='A'*64):
                self.assertEqual(run(),2)

            compound=dict(tap,bm02Bound='tap-compound-2',bm02TapDesign='M6x1-6H:14/M6x1-6H:10',
                          bm02Rim='35,30,7/90,30,10')
            for prefix in ('bm02Work','bm02Saved'):
                compound.update({prefix+'Face':'front/front',prefix+'Segments':'2/2',
                                 prefix+'Marks':'M6:C1X45,M6:CB10Z5',prefix+'Printed0':'M6:C1X45',prefix+'Printed1':'M6:CB10Z5'})
            mode='engbm02compoundpart'
            report.update(mode=mode,trial=compound)
            self.assertEqual(run(),0)
            self.assertNotEqual(run(trial=tap),0)
            for key,value in dict(bm02TapDesign='M6x1-6H:10/M6x1-6H:14',bm02WorkFace='both',
                                  bm02SavedPrinted0='M6:CB10Z5',bm02SavedSegments='1/1').items():
                self.assertNotEqual(run(trial={**compound,key:value}),0,key)
            mode='engbm02lhpart'
            lh=dict(tap,bm02Bound='tap-lh-through-2',bm02TapDesign='M10x1.5-6H-LH:15/M8x1.25-6H-RH:15',
                    bm02Rim='35,30,8.5/90,30,6.8')
            for prefix in ('bm02Work','bm02Saved'):
                lh.update({prefix+'Marks':'M10-LH,M8',prefix+'Printed0':'M10-LH'})
            report.update(mode=mode,trial=lh)
            self.assertEqual(run(),0)
            self.assertNotEqual(run(trial=tap),0)
            self.assertNotEqual(run(trial=dict(lh,bm02SavedPrinted0='M10')),0)
            with patch.dict(os.environ,SW_TEST_HOST='other'):
                self.assertEqual(run(),2)
            mode='engbm02finepart'
            fine=dict(tap,bm02Bound='tap-fine-through-2',bm02TapDesign='M10x1.25-6H:15/M12x1.5-6H:15',
                      bm02Rim='35,30,8.8/90,30,10.5')
            for prefix in ('bm02Work','bm02Saved'):
                fine.update({prefix+'Marks':'M10X1.25,M12X1.5',prefix+'Printed0':'M10X1.25',prefix+'Printed1':'M12X1.5'})
            report.update(mode=mode,trial=fine)
            self.assertEqual(run(),0)
            self.assertNotEqual(run(trial=lh),0)
            self.assertNotEqual(run(trial=dict(fine,bm02SavedPrinted0='M10')),0)
            self.assertNotEqual(run(trial=dict(fine,bm02WorkPrinted1='M12X1a5',bm02SavedPrinted1='M12X1a5')),0)
            self.assertNotEqual(run(trial=dict(fine,bm02TapDesign='M10x1.5-6H:15/M12x1.5-6H:15')),0)
            with patch.dict(os.environ,SW_TEST_HOST='other'):
                self.assertEqual(run(),2)
            mode='engbm02depthpart'
            depth=dict(tap,bm02Bound='tap-depth-2',bm02TapDesign='M8x1.25-6H:25/M8x1.25-6H:16',
                       bm02Rim='35,30,6.8/90,30,6.8',bm02Reopened='4')
            for prefix in ('bm02Work','bm02Saved'):
                depth.update({prefix+k:v for k,v in dict(Views='4',Sections='1',Face='both/front',
                    Remaining='0/2.957074',Segments='1/2',Thickness='25',Marks='M8,M8:Z16/D6.8:Z20/TIP118',
                    Printed0='M8',Printed1='M8:Z16/D6.8:Z20/TIP118').items()})
            report.update(mode=mode,trial=depth)
            self.assertEqual(run(),0)
            self.assertNotEqual(run(trial=fine),0)
            for key,value in dict(bm02WorkPrinted0='M8:Z25',bm02SavedPrinted1='M8:Z20/D6.8:Z16/TIP118',
                                  bm02WorkViews='3',bm02SavedSections='0',bm02WorkRemaining='0/5',
                                  bm02SavedSegments='1/1',bm02SavedFace='both/back',bm02WorkThickness='15',
                                  bm02Reopened='3',bm02SheetMm='210x297',bm02Bound='tap-through-2',
                                  bm02TapDesign='M8x1.25-6H:25/M8x1.25-6H:20').items():
                self.assertNotEqual(run(trial={**depth,key:value}),0,key)
            with patch.dict(os.environ,SW_TEST_HOST='other'):
                self.assertEqual(run(),2)
            hidden=dict(t,bm02Suppressed='170/90/12')
            mode='engbm02suppressedpart'
            report.update(mode=mode,trial=hidden)
            self.assertEqual(run(),0)
            self.assertNotEqual(run(trial=t),0)
            self.assertNotEqual(run(trial=dict(hidden,bm02SavedX='0,35,90,170')),0)
            for mode,base,other in (('engbm02drawing',t,tap),('engbm02tapdrawing',tap,t),
                                    ('engbm02suppresseddrawing',hidden,t),('engbm02lhdrawing',lh,tap),
                                    ('engbm02finedrawing',fine,lh),('engbm02depthdrawing',depth,fine),
                                    ('engbm02thindrawing',thin,tap),('engbm02compounddrawing',compound,tap)):
                existing=dict(entryPoint='SLDDRW',bm02Initial='4/0/0',bm02KeptX='0,35,90',
                              bm02Input='unchanged',bm02Repeat='unchanged',bm02InputSha256='d'*64)
                draw=dict(base,**existing)
                report.update(mode=mode,trial=draw)
                self.assertEqual(run(),0)
                self.assertNotEqual(run(trial=base),0)
                self.assertNotEqual(run(trial=dict(other,**existing)),0)
                for key,value in dict(bm02Initial='3/0/0',bm02KeptX='0,35',bm02Input='changed',
                                      bm02Repeat='changed',bm02InputSha256='b'*64).items():
                    self.assertNotEqual(run(trial={**draw,key:value}),0,key)

    def test_installed_h08_h12_single_bore_modes(self):
        from unittest.mock import patch
        for site,other in [('h08','h12'),('h12','h08')]:
            for drawing in (False,True):
                report=self.single_bore_report(site,drawing)
                mode=report['mode']
                trial=report['trial']
                def run(**change):
                    return self.sample(json.dumps(dict(report,**change)),mode).returncode
                with self.subTest(mode=mode), patch.dict(os.environ,SW_TEST_HOST='win10',SW_H13_PROFILE_SHA256=''):
                    self.assertEqual(run(),0)
                    self.assertNotEqual(run(**{other+'FilesVerified':True}),0)
                    self.assertNotEqual(run(**{site+'FilesVerified':False}),0)
                    self.assertNotEqual(run(trial=self.single_bore_report(site,not drawing)['trial']),0)
                    changes={site+'Bound':other.upper(),other+'Views':'3','h07Source':'unchanged',
                             site+'WorkRemaining':'1',site+'SavedSegments':'0',site+'WorkSegments':None,
                             site+'SavedRemaining':None,site+'WorkXRefs':'S/E',site+'SavedSections':'1',
                             site+'SavedMarks':'wrong',site+'Rim':'75,45,15',site+'DwgSha256':'e'*64,
                             site+'DxfSha256':'f'*64,site+'Delivery':'SLDDRW+PDF+DWG+DXF',
                             site+'Formats':'default/none/DWG/all',site+'KeptX':'0,75',site+'InputSha256':'a'*64}
                    for key,value in changes.items():
                        bad={**trial,key:value}
                        if value is None:
                            del bad[key]
                        self.assertNotEqual(run(trial=bad),0,key)
                        self.assertFalse((self.reports/(mode+'.log')).exists())
                    with patch.dict(os.environ,SW_TEST_HOST='other'):
                        self.assertEqual(run(),2)
                    with patch.dict(os.environ,SW_H13_PROFILE_SHA256='A'*64):
                        self.assertEqual(run(),2)

    def test_installed_h07_rejects_unrelated_or_incomplete_run(self):
        from unittest.mock import patch
        report=self.single_bore_report('h07')
        mode=report['mode']
        trial=report['trial']
        with patch.dict(os.environ,SW_TEST_HOST='win10',SW_H13_PROFILE_SHA256=''):
            def run(**change):
                return self.sample(json.dumps(dict(report,**change)),mode).returncode
            self.assertEqual(run(),0)
            drawing={k:v for k,v in self.single_bore_report('h07',True)['trial'].items() if trial.get(k)!=v}
            def supplement(row):
                return self.sample(json.dumps(dict(report,mode='engh07drawing',trial=row)),'engh07drawing').returncode
            self.assertEqual(supplement({**trial,**drawing}),0)
            self.assertNotEqual(supplement(trial),0)
            for key in drawing:
                self.assertNotEqual(run(trial={**trial,key:drawing[key]}),0,key)
                self.assertNotEqual(supplement({k:v for k,v in {**trial,**drawing}.items() if k!=key}),0,key)
            for key in ('h07Bound','h07Reopened','partHash','draftPair','h07Source','h07PdfSha256'):
                self.assertNotEqual(run(trial={k:v for k,v in trial.items() if k!=key}),0,key)
            for diff in (dict(h13Template={}),dict(h07FilesVerified=False),dict(remaining=1),
                         dict(moduleBeforeLoad=True),dict(inputChanged=False),dict(beforeClose=1)):
                self.assertNotEqual(run(**diff),0,diff)
            for diff in (dict(h07Reopened='4'),dict(h13Views='3'),dict(h07Discard='clean'),
                         dict(h12SavedSegments='4'),dict(h07WorkSegments='4'),dict(h07SavedRemaining='1'),
                         dict(h07WorkViews='4'),dict(h07SavedSections='1'),dict(h07CutMm='4,6,10,10,15'),
                         dict(h07WorkFace='rear'),dict(h07SavedMarks='D6:THRU,D10:Z4,D15:Z10'),
                         dict(h07SavedXRefs='E/S'),dict(h07ReviewButton='blocked'),
                         dict(h07PdfSha256=trial['h07DrawingSha256'])):
                self.assertNotEqual(run(trial=dict(trial,**diff)),0,diff)
                self.assertNotEqual(supplement({**trial,**drawing,**diff}),0,diff)
        with patch.dict(os.environ,SW_TEST_HOST='other'):
            self.assertEqual(self.sample('interrupt',mode).returncode,2)
        with patch.dict(os.environ,SW_TEST_HOST='win10',SW_H13_PROFILE_SHA256='A'*64):
            self.assertEqual(self.sample('interrupt',mode).returncode,2)

    def test_installed_h13_requires_delivery_and_distinct_product(self):
        self.check_h13_capture('engh13part')

    def test_installed_h13_existing_drawing_requires_both_sources(self):
        self.check_h13_capture('engh13drawing')

    def check_h13_capture(self,mode):
        from unittest.mock import patch
        trial=dict(stage='passed',entryPoint='SLDPRT',h13Bound='12',h13Views='3',draftPair='saved',h13ReviewButton='available',
                   h13Delivery='SLDDRW+PDF',h13Reopened='3',h13Source='unchanged',partHash='c'*64,
                   h13ThreadFirst='H10/H11',h13ReopenedThreadFirst='H10/H11',
                   h13PdfSha256='a'*64,h13DrawingSha256='b'*64,commandIds='1,2,3',fixtureId='a'*32)
        drawing=dict(h13InputSha256='d'*64,h13Input='unchanged',h13Initial='6/0/0',
                     h13KeptX='0,15,45,75,105,120',h13Repeat='unchanged')
        if mode=='engh13drawing':
            trial.update(drawing,entryPoint='SLDDRW')
        identity=dict(source='factory',config='B'*64,drawing='D'*64,format='E'*64)
        trial.update({'h13Template_'+k:v for k,v in identity.items()})
        report=dict(h13Template=identity,mode=mode,trial=trial,revision='29.5.1',closeMethod='WM_CLOSE',commandIds='1,2,3',
                    preloaded=False,loaded=True,unloaded=True,installModule=True,engineerHash='A'*64,
                    templateHash='B'*64,probeHash='C'*64,h13FilesVerified=True,loadCode=0,unloadCode=0,
                    beforeUnload=0,beforeClose=0,detachedAt='2026-12-28T00:01:00Z')
        with patch.dict(os.environ,SW_TEST_HOST='win10'):
            good=self.sample(json.dumps(report),mode)
            self.assertEqual(good.returncode,0,good.stderr)
            changes=[dict(h13Template=dict(identity,format='F'*64)),dict(registeredAt='now'),dict(probeHash=report['engineerHash']),
                     dict(preloaded=True,loadCode=2),dict(commandIds='1,1,3',trial=dict(trial,commandIds='1,1,3')),
                     dict(trial=dict(trial,h13PdfSha256=trial['h13DrawingSha256'])),
                     dict(trial=dict(trial,h13PreviewSha256='f'*64)),
                     dict(trial=dict(trial,h13ReviewButton='blocked')),dict(trial=dict(trial,h13Blockers='H35')),
                     dict(trial=dict(trial,h13Discard='clean')),dict(trial=dict(trial,h13Views='7')),
                     dict(status='failed'),dict(monitorPids=[12]),dict(remainingPids=[23])]
            if mode=='engh13drawing':
                changes.extend(dict(trial=dict(trial,**bad)) for bad in [
                    dict(entryPoint='SLDPRT'),dict(h13Initial='23/1/0'),dict(h13Input='changed'),
                    dict(h13KeptX='0,15,45,75,105,121'),dict(h13Repeat='changed'),
                    *(dict(h13InputSha256=sha) for sha in ('a'*64,'b'*64,'c'*64,'-'*64))])
            else:
                changes.extend((dict(trial=dict(trial,entryPoint='SLDDRW')),dict(trial=dict(trial,**drawing))))
            changes.extend([dict(h08FilesVerified=True),dict(trial=dict(trial,h12Bound='H12'))])
            changes.extend({key:None} for key in report)
            changes.extend(dict(trial=dict(trial,**{key:None})) for key in trial)
            for change in changes:
                with self.subTest(change=change):
                    bad=self.sample(json.dumps(dict(report,**change)),mode)
                    self.assertNotEqual(bad.returncode,0)
                    self.assertFalse((self.reports/(mode+'.log')).exists())
            self.assertEqual(len(list((self.reports/'runs').glob(mode+'-*/output.log'))),1+len(changes))
            with patch.dict(os.environ,SW_H13_PROFILE_SHA256='f'*64):
                self.assertNotEqual(self.sample(json.dumps(report),mode).returncode,0)
                configured=dict(identity,source='configured',config='F'*64)
                pinned=dict(report,h13Template=configured,trial=dict(trial,h13Template_source='configured',h13Template_config='F'*64))
                self.assertEqual(self.sample(json.dumps(pinned),mode).returncode,0)
            with patch.dict(os.environ,SW_H13_PROFILE_SHA256='invalid'):
                self.assertEqual(self.sample(json.dumps(report),mode).returncode,2)

    def test_system_close_requires_com_and_matching_callbacks(self):
        for mode in ('syscom','systest','bores','h13'):
            probe=mode!='syscom'
            report=dict(mode=mode,closeMethod='SC_CLOSE',inputChanged=False,
                        loaded=probe,unloaded=probe,revision='29.5.1',beforeClose=0,
                        detachedAt='2026-12-28T00:01:00Z')
            if probe:
                report.update(beforeRegister=0,loadCode=0,beforeUnload=0,unloadCode=0)
            if mode=='h13':
                report['trial']=dict(stage='passed',h13Bound='12')
                for trial in (dict(stage='passed'),dict(stage='failed',h13Bound='12'),
                              dict(stage='passed',h13Bound='11'),dict(stage='passed',h13Bound=12)):
                    self.assertNotEqual(self.sample(json.dumps(dict(report,trial=trial)),mode).returncode,0)
            if mode=='bores':
                report['trial']=dict(stage='passed',reopened='6+1+0',changedPair='4->5',issues='0')
                for field in report['trial']:
                    bad=dict(report,trial=dict(report['trial'],**{field:'missing'}))
                    self.assertNotEqual(self.sample(json.dumps(bad),mode).returncode,0)
            good=self.sample(json.dumps(report),mode)
            self.assertEqual(good.returncode,0,good.stderr)
            for key,value in report.items():
                with self.subTest(mode=mode,key=key):
                    bad=report.copy()
                    bad[key]=not value if isinstance(value,bool) else None
                    self.assertNotEqual(self.sample(json.dumps(bad),mode).returncode,0)
                    self.assertFalse((self.reports/(mode+'.log')).exists())
