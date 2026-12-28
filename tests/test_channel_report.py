"""Synthetic evidence and offline dispatcher checks. Never contact CAD."""
import unittest
from check_channel import check_report
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile


def sample(mode):
    cross='cross' in mode
    t=dict(stage='passed',entryPoint='SLDPRT' if mode.startswith('part') else 'SLDDRW',
           fixtureId='c'*32,channelModel='P06' if cross else 'P05',channelSectionPlane='XY' if cross else 'XZ',
           channelViews='5' if cross else '4',channelCut='axis',channelAreasMm2='540,540,540,540' if cross else '396,396',channelDiscard='clean',delivery='blocked',
           channelValues='40,66|4,8,16,20|6,8,33' if cross else '40,66|4,8,16,20')
    data=dict(mode=mode,revision='29.5.1',phase='done',status='passed',probeCleanup=True,monitorPids=[],
              monitorsBefore=0,monitorCorePercent=1.5,loaded=True,unloaded=True,exitOk=True,exitRequested=True,
              closed=True,exitCode=0,remaining=0,loadCode=0,unloadCode=0,errorReport=False,observationSeconds=10,
              eventCheck='clear',remainingPids=[],beforeUnload=0,beforeClose=0,trial=t,runId='b'*32,probeHash='a'*64)
    for i,k in enumerate(('startedAt','trialEnded','unloadedAt','detachedAt','closeRequestedAt','observedAt','finishedAt')):
        data[k]=f'2026-12-28T00:0{i}:00+08:00'
    return data


class ChannelReport(unittest.TestCase):
    def test_menu_evidence(self):
        for mode in ('deepchannel','partdeepchannel','crosschannel','partcrosschannel'):
            data=sample(mode)
            check_report(data,mode)
            for k in data['trial']:
                with self.subTest(mode=mode,key=k),self.assertRaises(ValueError):
                    check_report({**data,'trial':{**data['trial'],k:'missing'}},mode)
            for k,v in [('remainingPids',[1]),('monitorPids',[2]),('probeHash',''),('beforeClose',1),
                        ('monitorCorePercent',50),('mode','mixed'),('revision','30.0')]:
                with self.subTest(mode=mode,key=k),self.assertRaises(ValueError):
                    check_report({**data,k:v},mode)

    def test_dispatch(self):
        temp=tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        root=Path(temp.name)
        project=Path(__file__).resolve().parents[1]
        shutil.copy2(project/'sw.sh',root)
        (root/'tests').mkdir()
        shutil.copy2(project/'tests/run_plate.sh',root/'tests')
        shutil.copy2(project/'tests/check_channel.py',root/'tests')
        for script in ('v1_atlas.py','check_mixed.py','check_drawing.py','check_overlap_pdf.py'):
            (root/'tests'/script).symlink_to(project/'tests'/script)
        fake=root/'ssh'
        fake.write_text("""#!/usr/bin/env python3
import json,sys
args=sys.argv[-1].split()
if args[-1]=='remove':
    raise SystemExit(0)
assert args[-2]=='-RunId'
data=json.load(open(args[-3]+'.json'))
data['runId']=args[-1]
print(json.dumps(data))
""")
        fake.chmod(0o700)
        modes=('deepchannel','partdeepchannel','crosschannel','partcrosschannel')
        for mode in modes:
            (root/(mode+'.json')).write_text(json.dumps(sample(mode)))
        env=dict(os.environ,PATH=str(root)+os.pathsep+os.environ['PATH'])
        result=subprocess.run(['tests/run_plate.sh',*modes],cwd=root,env=env,capture_output=True,text=True)
        self.assertEqual(result.returncode,0,result.stderr)
        for mode in modes:
            specimen='P06' if 'cross' in mode else 'P05'
            self.assertIn(mode+' V1Atlas p.15 '+specimen,result.stdout)
            self.assertIn('PASS preview only '+specimen+' '+mode,result.stdout)
