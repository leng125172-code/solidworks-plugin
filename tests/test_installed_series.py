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
                              audit=self.audit,run_group=self.group,stamp=self.stamp,bore_evidence=self.bore).items():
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

    def bore(self,path,probe,live=False):
        if live:
            n=len(self.calls)//2
            path.write_text(json.dumps(dict(runId=f'{100*n+60:032x}',fixtureId=f'{100*n+61:032x}',
                startedAt=(self.start+timedelta(hours=6*n,minutes=-3)).isoformat(),
                finishedAt=(self.start+timedelta(hours=6*n,minutes=-1)).isoformat())))
        return json.loads(path.read_bytes())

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

    def test_h41_stops_before_timer(self):
        with patch.object(series,'bore_evidence',side_effect=ValueError('H41')):
            with self.assertRaisesRegex(ValueError,'H41'):
                series.run(self.stage)
        self.assertFalse(list(self.stage.glob('installed-series-*')))

    def test_seventh_session_binding(self):
        batch=series.run(self.stage)
        state=json.loads((batch/'summary.json').read_bytes())
        self.assertEqual(len(state['bores']),3)
        self.assertEqual(state['earliestEnd'],(self.start+timedelta(hours=14)).isoformat())
        (batch/'002-bores.json').write_bytes((batch/'001-bores.json').read_bytes())
        with self.assertRaises(ValueError):
            series.recheck(batch)

    def test_reject_mixed_bores_timeline(self):
        rows=cycle()
        bore=dict(runId='c'*32,fixtureId='d'*32,startedAt=rows[-1]['finishedAt'],
                  finishedAt=(self.start+timedelta(hours=1)).isoformat())
        series.validate_bores(rows,[bore])
        for change in (dict(runId=rows[0]['runId']),dict(fixtureId=rows[3]['trial']['fixtureId']),
                       dict(startedAt=rows[-1]['startedAt'])):
            with self.assertRaises(ValueError):
                series.validate_bores(rows,[dict(bore,**change)])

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


class BoreReplay(unittest.TestCase):
    def test_bores_replay_checks_raw_probe_hash_pdf_and_manifest(self):
        from hashlib import sha256
        import bore_archive
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder)
            run=root/'reports'/'runs'/('bores-'+'c'*32)
            native=run/'native'
            native.mkdir(parents=True)
            data=dict(runId='c'*32,probeHash='A'*64,revision='29.5.1',probeCleanup=True,
                      monitorPids=[],monitorsBefore=0,monitorCorePercent=1,closeMethod='SC_CLOSE',
                      inputChanged=False,startedAt='start',finishedAt='end',trial={})
            files={}
            for key,(_,file) in bore_archive.FILES.items():
                data['trial'][key]=files[file]=sha256(file.encode()).hexdigest()
            path=root/'001-bores.json'
            path.write_text(json.dumps(data))
            raw=run/'output.log'
            raw.write_bytes(path.read_bytes())
            manifest=native/'manifest.json'
            manifest.write_text(json.dumps(dict(runId=data['runId'],fixtureId='d'*32,
                probeHash=data['probeHash'],revision=data['revision'],entry='bores probe',sha256=files,
                logSha256=sha256(path.read_bytes()).hexdigest(),snapshotHashesVerified=True,missing=[])))
            with patch.object(series,'ROOT',root), patch('check_views.verify',return_value='d'*32), \
                 patch('bore_archive.check_file',side_effect=lambda p,k,d,h:data['trial'][k]) as check, \
                 patch('check_views.words'),patch('check_views.check_neighbor') as adjacent, \
                 patch('check_views.check_sheet') as sheet,patch('subprocess.run') as cli:
                series.bore_evidence(path,'A'*64)
                self.assertEqual((check.call_count,adjacent.call_count,sheet.call_count),(8,2,2))
                cli.assert_not_called()
                with self.assertRaises(ValueError):
                    series.bore_evidence(path,'B'*64)
                manifest.write_text('{}')
                with self.assertRaisesRegex(ValueError,'manifest'):
                    series.bore_evidence(path,'A'*64)
                raw.write_text('{}')
                with self.assertRaisesRegex(ValueError,'raw log'):
                    series.bore_evidence(path,'A'*64)
