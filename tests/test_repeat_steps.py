import json
from pathlib import Path
import tempfile
import unittest
from repeat_steps import repeat
from test_step_isolation import example


class Repeat(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root=Path(tmp.name)
        self.calls=0

    def fake(self,mode,folder):
        self.calls+=1
        n=self.calls
        record=example(mode)
        key=f'{n:032x}'
        record.update(probeHash='d'*64,runId=key)
        record['trial']['fixtureId']=key
        for k in record:
            if k.endswith('At') or k=='trialEnded':
                record[k]=record[k][:8]+f'{n:02}'+record[k][10:]
        src=Path('reports/runs')/(mode+'-'+key)
        (folder/'controller.log').write_text('Trial evidence: '+str(src)+'\n')
        (self.root/src).mkdir(parents=True)
        for path in [src/'output.log',Path('reports')/(mode+'.log')]:
            (self.root/path).write_text(json.dumps(record))

    def test_ordered(self):
        batch=repeat(2,['stepnotes','steppreview'],self.root,self.fake)
        self.assertEqual(len(list(batch.glob('*/result.json'))),4)
        self.assertEqual(json.loads((batch/'summary.json').read_text())['status'],'passed')

    def test_stop(self):
        def fail(mode,folder):
            self.fake(mode,folder)
            if self.calls==2:
                (self.root/'reports'/(mode+'.log')).write_text('{}')
        with self.assertRaises(ValueError):
            repeat(4,['stepnotes'],self.root,fail)
        self.assertEqual(self.calls,2)
        summary=next(self.root.glob('reports/series-*/summary.json'))
        self.assertEqual(json.loads(summary.read_text())['status'],'stopped')

    def test_validate_all_before_running(self):
        for args in [(0,['stepnotes']),(1,['stepnotes','unknown'])]:
            with self.assertRaises(ValueError):
                repeat(*args,self.root,self.fake)
        self.assertEqual(self.calls,0)

    def test_time_limit_finishes_current_case_without_another_start(self):
        batch=repeat(None,['stepnotes','steppreview'],self.root,self.fake,
                     hours=8,clock=lambda:self.calls*10000,binary='d'*64)
        summary=json.loads((batch/'summary.json').read_text())
        self.assertEqual((self.calls,summary['completedRounds'],summary['status']),(3,1,'passed'))

    def test_wrong_binary_stops(self):
        with self.assertRaises(ValueError):
            repeat(None,['stepnotes'],self.root,self.fake,hours=8,binary='a'*64)
        self.assertEqual(self.calls,1)

    def test_cad_failure_preserves_raw_evidence_and_stops(self):
        from subprocess import CalledProcessError
        def crash(mode,folder):
            self.fake(mode,folder)
            raw=next((self.root/'reports/runs').glob('*/output.log'))
            record=json.loads(raw.read_text())
            record.update(status='failed',failedAt='applicationEvent',
                          eventCheck='fault',faults=[dict(event=1000,code='c0000374')])
            raw.write_text(json.dumps(record))
            raise CalledProcessError(1,mode)
        with self.assertRaises(CalledProcessError):
            repeat(3,['stepnotes'],self.root,crash)
        batch=next(self.root.glob('reports/series-*'))
        state=json.loads((batch/'summary.json').read_text())
        self.assertEqual((state['status'],state['passed'],self.calls),('stopped',0,1))
        self.assertEqual(state['failure']['faults'][0]['code'],'c0000374')
        self.assertEqual(next(batch.glob('*/failed-output.log')).read_bytes(),
                         next(self.root.glob('reports/runs/*/output.log')).read_bytes())
