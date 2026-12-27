from datetime import datetime, timedelta, timezone
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import installed_series as series
from test_installed_audit import cycle


class SeriesTests(unittest.TestCase):
    def setUp(self):
        temp=tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root=Path(temp.name)
        self.stage=self.root/'reports'/'candidate'
        self.stage.mkdir(parents=True)
        self.draw=self.stage/'acceptance-00000001'
        self.restart=self.stage/'acceptance-00000002'
        self.draw.mkdir()
        self.restart.mkdir()
        self.clock=0
        self.calls=[]
        for key,value in dict(ROOT=self.root,host_alias=lambda:'win10',candidate=lambda s:('B','A'),
                              audit=self.audit,run_group=self.group,stamp=self.stamp).items():
            ctx=patch.object(series,key,value)
            ctx.start()
            self.addCleanup(ctx.stop)
        ctx=patch.object(series,'time')
        ctx.start().monotonic.side_effect=lambda:self.clock
        self.addCleanup(ctx.stop)
        self.start=datetime(2026,1,1,tzinfo=timezone.utc)

    def stamp(self):
        return (self.start+timedelta(seconds=self.clock)).isoformat()

    def group(self,stage,log,restart):
        self.calls.append(restart)
        dest=stage/f'acceptance-{len(self.calls)+2:08}'
        dest.mkdir()
        log.write_text(f'Installed results: {dest}\n')
        self.clock+=10800
        return dest

    def audit(self,draw,restart,live=False):
        n=int(draw.name[-8:])//2
        rows=cycle()
        for i,r in enumerate(rows):
            r['runId']=f'{100*n+i:032x}'
            r['trial']['fixtureId']=f'{100*n+i+10:032x}'
            base=self.start+timedelta(hours=6*(n-1)+i)
            r.update(startedAt=base.isoformat(),finishedAt=(base+timedelta(minutes=55)).isoformat())
        return rows,dict(package='A',product='B',probe='C',pdfs={str(i):i for i in range(6)},runs=[r['runId'] for r in rows])

    def test_fresh_preflight_excluded_from_duration(self):
        batch=series.run(self.stage)
        self.assertEqual(self.calls,[False,True]*3)
        self.assertEqual(series.recheck(batch),12)
        state=json.loads((batch/'summary.json').read_bytes())
        self.assertEqual(state['preflight'],['acceptance-00000003','acceptance-00000004'])
        self.assertEqual(state['elapsed'],43200)

    def test_fresh_stops_on_package_change(self):
        with patch.object(series,'candidate',side_effect=[('B','A'),('D','A')]):
            with self.assertRaises(ValueError):
                series.run(self.stage)
        self.assertEqual(self.calls,[False])
        self.assertFalse(list(self.stage.glob('installed-series-*')))

    def test_complete_rounds_and_offline_replay(self):
        batch=series.run(self.draw,self.restart)
        self.assertEqual(self.calls,[False,True]*2)
        self.assertEqual(series.recheck(batch),12)
        path=batch/'summary.json'
        state=json.loads(path.read_bytes())
        for data in (dict(status='running'),dict(elapsed=28799),dict(current='restart'),
                     dict(cycles=state['cycles'][:1]),dict(cycles=state['cycles'][::-1])):
            path.write_text(json.dumps(dict(state,**data)))
            with self.subTest(keys=list(data)),self.assertRaises(ValueError):
                series.recheck(batch)

    def test_stop_on_first_failure(self):
        with patch.object(series,'run_group',side_effect=subprocess.CalledProcessError(1,'run')) as call:
            with self.assertRaises(subprocess.CalledProcessError):
                series.run(self.draw,self.restart)
            self.assertEqual(call.call_count,1)
        summary=next(self.stage.glob('installed-series-*/summary.json'))
        self.assertEqual(json.loads(summary.read_bytes())['status'],'stopped')
        with self.assertRaises(ValueError):
            series.recheck(summary.parent)
