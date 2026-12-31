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

    def test_system_close_requires_com_and_matching_callbacks(self):
        for mode in ('syscom','systest','bores','h13','h13part'):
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
            if mode=='h13part':
                report['trial']=dict(stage='passed',h13Bound='12',entryPoint='SLDPRT',h13Views='3',
                                     h13AxesSha256='1'*64,h13ReopenedSha256='2'*64,
                                     h13Auxiliary='rear+ABC-discarded',h13AuxiliaryReopen='rear+ABC-17',h13Discard='clean')
                for field in ('h13AxesSha256','h13ReopenedSha256','h13AuxiliaryReopen'):
                    incomplete=report['trial'].copy()
                    del incomplete[field]
                    self.assertNotEqual(self.sample(json.dumps(dict(report,trial=incomplete)),mode).returncode,0)
                old=dict(report,trial=dict(report['trial'],h13Views='7'))
                self.assertNotEqual(self.sample(json.dumps(old),mode).returncode,0)
                for field in report['trial']:
                    bad=dict(report,trial=dict(report['trial'],**{field:'missing'}))
                    self.assertNotEqual(self.sample(json.dumps(bad),mode).returncode,0)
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
