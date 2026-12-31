"""TC-ERR-02 rejection evidence. Synthetic receipts and local files only."""
from hashlib import sha256
import json
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
from zipfile import ZipFile

import check_bm02_conflict as conflict
from check_engineer import verify_product
import test_installed_h07 as h07


class Conflict(unittest.TestCase):
    def setUp(self):
        base=h07.InstalledH07()
        base.setUp()
        self.digest=base.digest
        self.row=base.row.copy()
        del self.row['h07FilesVerified']
        def at(second):
            return f'2026-12-31T15:00:{second:02d}+08:00'
        self.trial=dict(stage='passed',entryPoint='SLDPRT',commandIds='51,52,53',fixtureId='c'*32,
                        partHash=sha256(b'part').hexdigest(),bm02ConflictInput='35/30/20/M12',
                        bm02DatumPrompt='verified',bm02ConflictCode='H20',bm02ConflictSite='35/30',
                        bm02ConflictDelivery='none',bm02ConflictDocuments='1',bm02Source='unchanged')
        self.row.update(mode=conflict.MODE,trial=self.trial,bm02ConflictVerified=True,frameReady=True,
                        process=41,session=1,startedAt=at(0),trialEnded=at(20),unloadedAt=at(21),
                        detachedAt=at(22),closeRequestedAt=at(23),observedAt=at(24),finishedAt=at(35),
                        monitorSamples=[dict(pid=17,started=at(1),at=at(s),cpu=s*.02) for s in (2,7,12)])

    def use_drawing(self):
        self.row['mode']=conflict.DRAWING
        del self.trial['bm02DatumPrompt']
        self.trial.update(entryPoint='SLDDRW',bm02Initial='3/0/0',bm02Input='unchanged',
                          bm02KeptX='0,35',bm02ConflictDocuments='2',
                          bm02InputSha256=sha256(b'original').hexdigest())

    def test_drawing_keeps_original_datum_and_both_inputs(self):
        with self.assertRaises(ValueError):
            verify_product(dict(self.row,mode=conflict.DRAWING),conflict.DRAWING,self.digest)
        self.use_drawing()
        with self.assertRaises(ValueError):
            verify_product(dict(self.row,mode=conflict.MODE),conflict.MODE,self.digest)
        def check(trial):
            verify_product(dict(self.row,trial=trial),conflict.DRAWING,self.digest)
        check(self.trial)
        for key in self.trial:
            with self.subTest(missing=key),self.assertRaises(ValueError):
                check({k:v for k,v in self.trial.items() if k!=key})
        changes=dict(entryPoint='SLDPRT',bm02Initial='4/0/0',bm02Input='changed',bm02KeptX='0,90',
                     bm02DatumPrompt='verified',bm02ConflictDocuments='1',bm02ConflictDelivery='SLDDRW',
                     bm02InputSha256=self.trial['partHash'],partHash='invalid',bm02OpenLock='absent',
                     bm02ConflictCode='H41',bm02ConflictSite='30/35',bm02Blockers='H20',draftPair='saved')
        for k,v in changes.items():
            with self.subTest(mutation=k),self.assertRaises(ValueError):
                check(dict(self.trial,**{k:v}))

    def test_conflict_requires_h20_location_and_intact_input(self):
        def check(trial):
            verify_product(dict(self.row,trial=trial),conflict.MODE,self.digest)
        check(self.trial)
        for key in self.trial:
            with self.subTest(missing=key),self.assertRaises(ValueError):
                check({k:v for k,v in self.trial.items() if k!=key})
        changes=dict(entryPoint='SLDDRW',bm02ConflictInput='35/30/10.2/M12',bm02DatumPrompt='cancelled',
                     bm02ConflictCode='H41',bm02ConflictSite='30/35',bm02ConflictDelivery='SLDDRW+PDF',
                     bm02ConflictDocuments=1,bm02Source='changed',fixtureId=self.row['runId'],partHash='A'*64,
                     draftPair='saved',bm02Blockers='H20',bm02Retained='active',bm02Delivery='none',
                     bm02Bound='plain-through-2',bm02PdfSha256='a'*64,deliveryBlocked='H20',h07Bound='H07')
        for k,v in changes.items():
            with self.subTest(mutation=k),self.assertRaises(ValueError):
                check(dict(self.trial,**{k:v}))

    def test_session_does_not_accept_normal_delivery_or_incomplete_shutdown(self):
        changes=dict(runId='not-a-run',bm02ConflictVerified=1,bm02FilesVerified=True,h13FilesVerified=True,
                     beforeRegister=0,inputChanged=False,inputPolicy='other',moduleBeforeLoad=True,
                     closeMethod='SC_CLOSE',remaining=1,exitCode=1,probeCleanup=False,monitorPids=[17],
                     probeHash='b'*64,templateHash='',engineerHash='F'*64,beforeClose=1,failedAt='close',
                     monitorsBefore=False,monitorCorePercent=1,monitorSamples=[],frameReady=False,
                     detachedAt=self.row['observedAt'],finishedAt=self.row['observedAt'],session=0)
        for k,v in changes.items():
            with self.subTest(mutation=k),self.assertRaises(ValueError):
                verify_product(dict(self.row,**{k:v}),conflict.MODE,self.digest)
        from test_installed_bm02 import BM02Receipt
        import check_installed_bm02 as bm
        for mode in bm.MODES:
            success=BM02Receipt()
            success.configure(mode)
            for row,entry in [(dict(self.row,mode=mode),mode),
                              (dict(success.row,mode=conflict.MODE,bm02ConflictVerified=True),conflict.MODE),
                              (dict(success.row,bm02ConflictVerified=True),mode),
                              (dict(success.row,trial=dict(success.trial,bm02ConflictCode='H20')),mode)]:
                with self.subTest(mode=mode,entry=entry),self.assertRaises(ValueError):
                    verify_product(row,entry,self.digest)

    def test_original_receipt_package_and_source_only(self):
        self.audit_inputs({'demo.SLDPRT':b'part'})

    def test_drawing_archive_requires_both_original_files(self):
        self.use_drawing()
        self.audit_inputs({'demo.SLDPRT':b'part','demo.SLDDRW':b'original'})

    def audit_inputs(self,files):
        with TemporaryDirectory() as tmp,patch.object(conflict,'ROOT',Path(tmp)),\
                patch.dict(os.environ,SW_TEST_HOST='win10'),patch.object(conflict.subprocess,'run') as scp:
            stage=Path(tmp)/'stage'
            mode=self.row['mode']
            out=stage/'acceptance'/mode
            out.mkdir(parents=True)
            (stage/'SWPlateAssistant.dll').write_bytes(b'dll')
            (stage/'templates.json').write_bytes(b'templates')
            with ZipFile(stage/'SWPlateAssistant-candidate.zip','w') as z:
                for name in ('SWPlateAssistant.dll','templates.json'):
                    z.write(stage/name,name)
                z.writestr('Setup.ps1','setup')
                z.writestr('README.md','readme')
            folder='reports/runs/'+mode+'-'+self.row['runId']
            run=Path(tmp)/folder
            run.mkdir(parents=True)
            raw=json.dumps(self.row).encode()
            def record(payload):
                (out/'result.json').write_bytes(payload)
                (run/'output.log').write_bytes(payload)
                (out/'controller.log').write_bytes(('Trial evidence: '+folder+'\n').encode()+payload)
            def audit(fetch=False):
                return conflict.audit(stage,out,fetch)
            fixture=self.trial['fixtureId']
            dest=out/fixture
            source=dest/'demo.SLDPRT'
            def transfer(cmd,**kwargs):
                self.assertEqual(cmd[0],'scp')
                name=cmd[-1].name
                self.assertEqual(cmd[-2],f'win10:AppData/Local/SWOffline/fixtures/{fixture}/{name}')
                cmd[-1].write_bytes(files[name])
            scp.side_effect=transfer
            record(raw)
            with patch.dict(os.environ,SW_TEST_HOST='win11'),self.assertRaises(ValueError):
                audit(True)
            other=conflict.DRAWING if mode==conflict.MODE else conflict.MODE
            out.rename(out.with_name(other))
            with self.assertRaises(ValueError):
                conflict.audit(stage,out.with_name(other),True)
            out.with_name(other).rename(out)
            record(b'{"mode":"engbm02part",'+raw[1:])
            with self.assertRaisesRegex(ValueError,'duplicate'):
                audit(True)
            for key in ('templateHash','engineerHash'):
                record(json.dumps(dict(self.row,**{key:'E'*64})).encode())
                with self.assertRaises(ValueError):
                    audit(True)
            record(raw)
            for path in (out/'controller.log',run/'output.log'):
                path.write_bytes(b'other')
                with self.assertRaisesRegex(ValueError,'raw receipt'):
                    audit(True)
                record(raw)
            scp.assert_not_called()
            if mode==conflict.DRAWING:
                def bad_drawing(cmd,**kwargs):
                    transfer(cmd,**kwargs)
                    if cmd[-1].name=='demo.SLDDRW':
                        cmd[-1].write_bytes(b'wrong')
                scp.side_effect=bad_drawing
                with self.assertRaisesRegex(ValueError,'changed source demo.SLDDRW'):
                    audit(True)
                self.assertFalse(dest.exists())
                scp.reset_mock()
                scp.side_effect=transfer
            self.assertEqual(audit(True),source)
            self.assertEqual(audit(),source)
            with self.assertRaises(ValueError):
                audit(True)
            self.assertEqual(scp.call_count,len(files))
            extra='demo.SLDDRW' if mode==conflict.MODE else 'demo-复核.SLDDRW'
            for path in (out/'export.pdf',dest/extra,dest/'other.DWG'):
                path.write_bytes(b'unexpected')
                with self.assertRaises(ValueError):
                    audit()
                path.unlink()
            for name,contents in files.items():
                path=dest/name
                path.write_bytes(b'changed')
                with self.assertRaisesRegex(ValueError,'changed source'):
                    audit()
                path.unlink()
                with self.assertRaisesRegex(ValueError,'source only'):
                    audit()
                path.symlink_to(run/'output.log')
                with self.assertRaisesRegex(ValueError,'redirected'):
                    audit()
                path.unlink()
                path.write_bytes(contents)
