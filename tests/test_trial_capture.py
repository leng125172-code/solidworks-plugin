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

    def sample(self,case):
        env=dict(os.environ,CASE=case,PATH=str(self.root)+os.pathsep+os.environ['PATH'])
        return subprocess.run(['./sw.sh','mixed'],cwd=self.root,env=env,capture_output=True)

    def test_publish_only_matching_success(self):
        result=self.sample('{}')
        self.assertEqual(result.returncode,0,result.stderr)
        out,=(self.reports/'runs').glob('mixed-*/output.log')
        self.assertEqual(self.latest.read_bytes(),out.read_bytes())
        self.assertEqual(out.parent.name,'mixed-'+json.loads(out.read_bytes())['runId'])
        self.assertEqual((out.parent/'previous.log').read_bytes(),self.previous)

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
