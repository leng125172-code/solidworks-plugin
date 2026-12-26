from datetime import datetime, timedelta
import json
from pathlib import Path
import tempfile
import unittest

from installed_report import collect, measurements, render
from test_installed_audit import cycle


def sampled(row):
    def at(sec):
        return (datetime.fromisoformat(row['startedAt'])+timedelta(seconds=sec)).isoformat()
    samples=[dict(pid=31,started=at(1),at=at(t),cpu=c) for t,c in [(2,.1),(7,.2),(12,.3)]]
    return dict(row,closeRequestedAt=at(45),observedAt=at(49),observationSeconds=10,
                monitorSamples=samples,monitorCorePercent=2)


class ReportChecks(unittest.TestCase):
    def test_recompute_cpu_and_exit(self):
        row=sampled(cycle()[0])
        span,usage,close,after=measurements(row)
        self.assertEqual((span,close,after),(10,4,11))
        self.assertAlmostEqual(usage,2)
        for key,value in [('monitorCorePercent',.01),('observationSeconds',12),
                          ('observedAt',row['finishedAt']),('monitorSamples',row['monitorSamples'][:2])]:
            with self.subTest(key=key),self.assertRaises(ValueError):
                measurements(dict(row,**{key:value}))

    def test_invalid_middle_sample(self):
        for field,value in [('pid',42),('started','changed'),('cpu',.09),('cpu',float('nan')),
                            ('at','2026-01-01T00:00:01+00:00')]:
            row=sampled(cycle()[0])
            row['monitorSamples'][1][field]=value
            with self.subTest(field=field),self.assertRaises(ValueError):
                measurements(row)

    def test_no_pass_for_partial(self):
        rows=[sampled(row) for row in cycle()]
        state=dict(status='running',current='002-draw',updated=rows[-1]['finishedAt'],
                   cycles=[{}],baseline=dict(package='A'*64),elapsed=660)
        text=render(state,rows,True)
        self.assertIn('尚未验收',text)
        self.assertNotIn('审计通过',text)
        self.assertIn('6 次会话',text)
        self.assertIn('2.000%',text)
        with self.assertRaises(ValueError):
            render(state,rows[:-1],True)
        with self.assertRaises(ValueError):
            render(state,rows,False)
        with tempfile.TemporaryDirectory() as tmp:
            path=Path(tmp)
            (path/'summary.json').write_text(json.dumps(state))
            with self.assertRaises(ValueError):
                collect(path,False)
            state['status']='stopped'
            (path/'summary.json').write_text(json.dumps(state))
            with self.assertRaises(ValueError):
                collect(path,True)
