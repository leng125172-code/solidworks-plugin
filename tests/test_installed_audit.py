from datetime import datetime, timedelta, timezone
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile
from audit_installed import DRAW, RESTART, candidate, compare_source, timeline


def cycle():
    start=datetime(2026,1,1,tzinfo=timezone.utc)
    return [dict(mode=m,runId=f'{i:032x}',probeHash='A'*64,engineerHash='B'*64,
                 startedAt=(start+timedelta(minutes=i*2)).isoformat(),
                 finishedAt=(start+timedelta(minutes=i*2+1)).isoformat(),
                 trial=dict(fixtureId=f'{i+100:032x}')) for i,m in enumerate(DRAW+RESTART)]


class InstalledAudit(unittest.TestCase):
    def test_reject_mixed_or_replayed_sessions(self):
        rows=cycle()
        timeline(rows)
        for bad in (rows[:-1],rows+rows,rows[::-1],[]):
            with self.assertRaises(ValueError):
                timeline(bad)
        for key,value in [('runId',rows[0]['runId']),('trial',rows[1]['trial']),
                          ('engineerHash','C'*64),('probeHash','C'*64),
                          ('startedAt',rows[0]['startedAt']),('finishedAt',rows[2]['startedAt'])]:
            bad=cycle()
            bad[2][key]=value
            with self.subTest(key=key),self.assertRaises(ValueError):
                timeline(bad)

    def test_zip_and_staging_must_agree(self):
        with tempfile.TemporaryDirectory() as temp:
            stage=Path(temp)
            with ZipFile(stage/'SWPlateAssistant-candidate.zip','w') as z:
                for file in ('Setup.ps1','SWPlateAssistant.dll','README.md','templates.json'):
                    (stage/file).write_bytes(b'original')
                    z.write(stage/file,file)
            candidate(stage)
            (stage/'SWPlateAssistant.dll').write_bytes(b'changed')
            with self.assertRaises(ValueError):
                candidate(stage)

    @patch('audit_installed.host_alias',return_value='win10')
    @patch('audit_installed.subprocess.run')
    def test_pdf_source_must_match(self,run,host):
        run.side_effect=lambda argv,check: Path(argv[-1]).write_bytes(b'actual')
        with tempfile.TemporaryDirectory() as temp:
            path=Path(temp)/'test.pdf'
            path.write_bytes(b'actual')
            compare_source('a'*32,'wider.pdf',path)
            path.write_bytes(b'stale')
            for fixture,name in [('a'*32,'wider.pdf'),('..','wider.pdf'),('b'*32,'../wider.pdf')]:
                with self.assertRaises(ValueError):
                    compare_source(fixture,name,path)
            self.assertEqual(run.call_count,2)
