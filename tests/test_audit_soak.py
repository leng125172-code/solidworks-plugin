"""Synthetic host-side audit checks. No access to the VM or real reports."""
import json
from datetime import datetime,timedelta,timezone
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from audit_soak import audit
from check_step_series import MODES
from repeat_steps import PDFS
from test_step_isolation import example


class SoakAudit(unittest.TestCase):
    def setUp(self):
        temp=tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.batch=Path(temp.name)/'batch'
        self.batch.mkdir()
        start=datetime(2026,1,1,tzinfo=timezone.utc)
        end=(start+timedelta(hours=8)).isoformat()
        self.summary=self.batch/'summary.json'
        self.state=dict(status='passed',hours=8,startedAt=start.isoformat(),deadline=end,
                        updatedAt=end,elapsedSeconds=28800,passed=4,completedRounds=1,
                        modes=MODES,probeHash='b'*64,current=None)
        self.summary.write_text(json.dumps(self.state))
        for i,mode in enumerate(MODES):
            key=f'{i:032x}'
            report=example(mode)
            report.update(runId=key,probeHash=self.state['probeHash'])
            report['trial']['fixtureId']=key
            for k in list(report):
                if k.endswith('At') or k=='trialEnded':
                    report[k]=(datetime.fromisoformat(report[k])+timedelta(hours=2*i)).isoformat()
            folder=self.batch/f'001-0{i+1}-{mode}'
            folder.mkdir()
            raw=Path('runs')/(mode+'-'+key)
            (self.batch.parent/raw).mkdir(parents=True)
            (folder/'controller.log').write_text('Trial evidence: reports/'+str(raw)+'\n')
            for dest in (folder/'result.json',self.batch.parent/raw/'output.log'):
                dest.write_text(json.dumps(report))
            for pdf in PDFS.get(mode,[]):
                (folder/pdf).touch()

    def test_rechecks_every_pdf(self):
        with patch('audit_soak.check_sheet') as sheet, patch('audit_soak.words'), patch('audit_soak.check_gb_frame') as frame:
            self.assertEqual(audit(self.batch),(4,3))
            self.assertEqual(sorted(c.args[2] for c in sheet.call_args_list),['12','8','8'])
            self.assertEqual(frame.call_count,3)

    def test_missing_evidence(self):
        for changes in (dict(status='stopped'),dict(elapsedSeconds=28799),dict(passed=3),
                        dict(failure={}),dict(probeHash='a'*64),dict(modes=['stepdrain'])):
            self.summary.write_text(json.dumps(dict(self.state,**changes)))
            with self.assertRaises(ValueError):
                audit(self.batch)
        self.summary.write_text(json.dumps(self.state))
        next(self.batch.glob('*/*.pdf')).unlink()
        with self.assertRaisesRegex(ValueError,'PDF set'):
            audit(self.batch)

    def test_changed_copy(self):
        next(self.batch.glob('*/result.json')).write_text('{}')
        with self.assertRaisesRegex(ValueError,'raw evidence'):
            audit(self.batch)
