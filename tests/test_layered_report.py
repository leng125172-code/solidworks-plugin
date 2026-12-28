"""Synthetic B01–B10 sessions. Only a local fake SSH command is used."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

from functools import lru_cache
from hashlib import sha256
from layered_fixture import write_fixture
from check_layered import check_log, check_report
from test_channel_report import sample as session


CASES={'layered':'SLDDRW','partlayered':'SLDPRT','layeredpair':'SLDDRW','partlayeredpair':'SLDPRT'}


@lru_cache(maxsize=1)
def artifacts():
    with tempfile.TemporaryDirectory() as temp:
        pdf=Path(temp)/'sample.pdf'
        text=write_fixture(pdf)
        return text,pdf.read_bytes(),b'mock drawing for dispatch test'


def sample(mode):
    data=session(mode)
    data['trial']=dict(stage='passed',entryPoint=CASES[mode],fixtureId='d'*32,layeredCollision='protected',
                       layeredModel='B01-B10',layeredViews='8',layeredCuts='A:2|B:5|C:6,9|D:7',
                       layeredHatches='2,1,3,3',layeredDepths='6,(10)|7,(9)|4,5,(11)|5,6,(5)',
                       layeredCoordinates='6,6,2,2',layeredAngles='30,60',
                       layeredWindowRadius='4-R4贯穿', layeredSlotCenter='75,100',
                       layeredAssociations='checked',layeredScales='1,1,0.5,0.4|0.5,0.5,0.5,0.5')
    if mode.endswith('pair'):
        text,pdf,drawing=artifacts()
        data['trial'].update(delivery='published',draftPair='saved',draftReopen='checked',layeredReopenDigest='checked',
                             layeredText=text,layeredPdfSha256=sha256(pdf).hexdigest(),
                             layeredDrawingSha256=sha256(drawing).hexdigest())
    else:
        data['trial'].update(delivery='blocked',layeredDiscard='clean')
    return data


class LayeredReport(unittest.TestCase):
    def test_required_fields(self):
        for mode in CASES:
            data=sample(mode)
            check_report(data,mode)
            for key in data['trial']:
                for value in (None,'missing'):
                    trial=data['trial'].copy()
                    if value is None:
                        del trial[key]
                    else:
                        trial[key]=value
                    with self.subTest(mode=mode,key=key,value=value),self.assertRaises(ValueError):
                        check_report({**data,'trial':trial},mode)

    def test_wrong_association(self):
        for mode in CASES:
            data=sample(mode)
            # Preserve totals while switching sections, depths or entry points.
            for key,bad in [('layeredCuts','A:2|B:5|C:6,7|D:9'),('layeredHatches','2,3,1,3'),
                            ('layeredDepths','6,(10)|7,(9)|4,5,(11)|6,5,(5)'),
                            ('layeredDepths','6,(10)|7,(9)|4,5,(11)|5,6,5'),
                            ('layeredCoordinates','6,2,6,2'),('layeredAngles','60,30'),
                            ('layeredSlotCenter','64.61,94'),('layeredSlotCenter','100,75'),
                            ('layeredWindowRadius','3-R4贯穿'),('layeredWindowRadius','4-R5贯穿'),
                            ('layeredWindowRadius','4-R4'),('layeredWindowRadius','4-R4未贯穿'),
                            ('layeredScales','1,1,0.4,0.5|0.5,0.5,0.5,0.5'),
                            ('layeredViews',8),('entryPoint',next(v for v in CASES.values() if v!=CASES[mode])),
                            ('draftIssue','G66'),('delivery','saved')]:
                with self.subTest(mode=mode,key=key,bad=bad),self.assertRaises(ValueError):
                    check_report({**data,'trial':{**data['trial'],key:bad}},mode)

    def test_mixed_delivery_evidence(self):
        for mode in CASES:
            data=sample(mode)
            extra={'layeredDiscard':'clean'} if mode.endswith('pair') else {'draftPair':'saved','draftReopen':'checked','layeredReopenDigest':'checked'}
            for key,value in extra.items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    check_report({**data,'trial':{**data['trial'],key:value}},mode)
            other=mode[:-4] if mode.endswith('pair') else mode+'pair'
            with self.subTest(mode=mode),self.assertRaises(ValueError):
                check_report({**data,'trial':sample(other)['trial']},mode)

    def test_session_errors(self):
        for mode in CASES:
            data=sample(mode)
            for key,bad in [('mode','mixed'),('revision','30.0'),('status','failed'),('phase','drawing'),
                            ('monitorPids',[1]),('monitorCorePercent',50),('remainingPids',[1]),
                            ('observationSeconds',float('inf')),('beforeClose',1),('errorReport',True),
                            ('loaded',False),('exitOk',False),('probeCleanup',False),('timeout',False),
                            ('runId','0'*32),('probeHash','z'*64),('trial',None),('finishedAt',data['startedAt'])]:
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    check_report({**data,key:bad},mode)

    def test_archive(self):
        with tempfile.TemporaryDirectory() as temp:
            reports=Path(temp)
            data=sample('layered')
            latest=reports/'layered.log'
            raw=(json.dumps(data)+'\r\n').encode('utf-8-sig')
            latest.write_bytes(raw)
            with self.assertRaisesRegex(ValueError,'archive'):
                check_log(reports,'layered')
            output=reports/'runs'/('layered-'+data['runId'])/'output.log'
            output.parent.mkdir(parents=True)
            output.write_bytes(raw)
            self.assertEqual(check_log(reports,'layered'),data)
            latest.write_bytes(raw.replace(b'\r\n',b'\n'))
            with self.assertRaisesRegex(ValueError,'archive'):
                check_log(reports,'layered')
            duplicate=raw.replace(b'"layeredViews":',b'"layeredViews": "7", "layeredViews":')
            output.write_bytes(duplicate)
            latest.write_bytes(duplicate)
            with self.assertRaisesRegex(ValueError,'duplicate'):
                check_log(reports,'layered')

    def test_dispatch(self):
        project=Path(__file__).resolve().parents[1]
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp)
            (root/'tests').mkdir()
            for script in ('sw.sh','tests/run_plate.sh','tests/check_layered.py'):
                shutil.copy2(project/script,root/script)
            for script in ('v1_atlas.py','offline_host.py','layered_pdf.py','check_channel.py','check_mixed.py','check_drawing.py','check_overlap_pdf.py'):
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
            _,pdf,drawing=artifacts()
            (root/'demo-复核.pdf').write_bytes(pdf)
            (root/'demo-复核.SLDDRW').write_bytes(drawing)
            scp=root/'scp'
            scp.write_text("""#!/usr/bin/env python3
import shutil,sys
from pathlib import Path
remote,dest=sys.argv[-2:]
assert remote.endswith('/fixtures/'+'d'*32+'/demo-复核/'+Path(dest).name)
shutil.copyfile(Path(dest).name,dest)
""")
            scp.chmod(0o700)
            env=dict(os.environ,PATH=str(root)+os.pathsep+os.environ['PATH'])
            for mode in CASES:
                (root/(mode+'.json')).write_text(json.dumps(sample(mode)))

            def dispatch(modes=CASES):
                return subprocess.run(['tests/run_plate.sh',*modes],cwd=root,env=env,capture_output=True,text=True)

            result=dispatch()
            self.assertEqual(result.returncode,0,result.stderr)
            for mode in CASES:
                for i in range(1,11):
                    page=13 if i<=5 else 14
                    self.assertTrue(any(line.startswith(f'{mode} V1Atlas p.{page} B{i:02} ') for line in result.stdout.splitlines()))
                status='PASS pair reopened' if mode.endswith('pair') else 'PASS preview only'
                self.assertIn(status+' B01-B10 '+mode+' ',result.stdout)
                check_log(root/'reports',mode)
            self.assertEqual(result.stdout.count('Matched PDF labels 60'),2)
            bad=sample('layered')
            bad['trial']['layeredDepths']='6,(10)|7,(9)|4,5,(11)|5,6,5'
            (root/'layered.json').write_text(json.dumps(bad))
            result=dispatch()
            self.assertNotEqual(result.returncode,0)
            self.assertIn('layeredDepths',result.stderr)
            self.assertNotIn('Running partlayered',result.stdout)
            self.assertEqual(len(list((root/'reports/runs').glob('partlayered-*'))),1)
            for mode in CASES:
                bad=sample(mode)
                if mode=='layered':
                    del bad['trial']['layeredWindowRadius']
                else:
                    bad['trial']['layeredWindowRadius']='4-R4'
                (root/(mode+'.json')).write_text(json.dumps(bad))
                result=dispatch([mode])
                self.assertNotEqual(result.returncode,0)
                self.assertIn('layeredWindowRadius',result.stderr)
                self.assertNotIn(' B01-B10 '+mode+' ',result.stdout)
