import json
from pathlib import Path
import unittest
from check_installed_panel import inspect_session


class InstalledPanelChecks(unittest.TestCase):
    def test_combined_requirements(self):
        # Synthetic session to exercise validation only. Never write as evidence.
        for base,entry in [('panel','SLDDRW'),('partpanel','SLDPRT')]:
            mode='eng'+base
            source=Path(__file__).resolve().parents[1]/'reports'/(base+'.log')
            old=json.loads(source.read_text(encoding='utf-8-sig'))
            with self.assertRaises(ValueError):
                inspect_session(old,mode,'A'*64)
            trial=dict(old['trial'],entryPoint=entry,commandIds='1,2,3')
            session=dict(old,mode=mode,trial=trial,engineerHash='A'*64,probeHash='B'*64,
                         commandIds='1,2,3',installModule=True,preloaded=False,beforeUnload=0)
            self.assertEqual(inspect_session(session,mode,'A'*64),trial['fixtureId'])
            for change in [dict(engineerHash='C'*64),dict(probeHash='A'*64),
                           dict(installModule=False),dict(commandIds='2,3,4'),
                           dict(trial=dict(trial,panelNotes='')),
                           dict(trial=dict(trial,linkedWindow='unchanged')),
                           dict(trial=dict(trial,entryPoint='SLDDRW' if entry=='SLDPRT' else 'SLDPRT'))]:
                with self.subTest(mode=mode,keys=list(change)),self.assertRaises(ValueError):
                    inspect_session({**session,**change},mode,'A'*64)

    def test_archive_replay(self):
        from tempfile import TemporaryDirectory
        from unittest.mock import patch
        import shutil
        import check_installed_panel as checker
        evidence=Path(__file__).resolve().parents[1]/'reports'
        old=json.loads((evidence/'partpanel.log').read_text(encoding='utf-8-sig'))
        mode='engpartpanel'
        with TemporaryDirectory() as tmp,patch.object(checker,'ROOT',Path(tmp)):
            out=Path(tmp)
            (out/'SWPlateAssistant.dll').write_bytes(b'test')
            raw=json.dumps(dict(old,mode=mode)).encode()
            (out/'result.json').write_bytes(raw)
            run='reports/runs/'+mode+'-'+old['runId']
            (out/run).mkdir(parents=True)
            (out/run/'output.log').write_bytes(raw)
            (out/'controller.log').write_text('Trial evidence: '+run+'\n')
            fixture=old['trial']['fixtureId']
            def copy(cmd,check):
                dest=Path(cmd[-1])
                self.assertIn('/fixtures/'+fixture+'/',cmd[-2])
                shutil.copyfile(evidence/'partpanel'/fixture/dest.name,dest)
            with patch.object(checker,'verify_product'),patch.object(checker,'host_alias',return_value='win10'), \
                    patch.object(checker,'subprocess') as scp,patch('builtins.print'):
                scp.run.side_effect=copy
                checker.audit(mode,out,out,fetch=True)
                checker.audit(mode,out,out)
                self.assertEqual(scp.run.call_count,2)
                self.assertEqual(sorted(p.name for p in out.glob('*.pdf')),['window-R4.pdf','window-R5.pdf'])
                for r in [4,5]:
                    name=f'window-R{r}.pdf'
                    self.assertEqual((out/name).read_bytes(),(evidence/'partpanel'/fixture/name).read_bytes())
                (out/'controller.log').write_text('Trial evidence: '+run+'\nmodified\n')
                with self.assertRaisesRegex(ValueError,'changed panel archive'):
                    checker.audit(mode,out,out)
                (out/'controller.log').write_text('Trial evidence: reports/runs/wrong\n')
                with self.assertRaisesRegex(ValueError,'controller identity'):
                    checker.audit(mode,out,out)
