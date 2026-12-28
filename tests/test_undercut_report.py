"""G02/G03 synthetic log checks. All dispatch uses local fake SSH."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

from check_undercut import check_report
from test_channel_report import sample as session


CASES={'teeslot':('G02','SLDDRW'),'partteeslot':('G02','SLDPRT'),
       'dovetail':('G03','SLDDRW'),'partdovetail':('G03','SLDPRT')}


def sample(mode):
    data=session(mode)
    specimen,entry=CASES[mode]
    front,side,angle={'G02':('10,15,40,66','6,11,16,20','none'),
                      'G03':('12,14,40,66','8,16','60')}[specimen]
    data['trial']=dict(stage='passed',entryPoint=entry,fixtureId='e'*32,delivery='blocked',
                       grooveModel=specimen,grooveDiscard='clean',grooveViews='4',grooveSectionMm2='480.000' if specimen=='G02' else '507.050',
                       grooveFront=front,grooveSide=side,grooveAngle=angle,grooveAssociations='checked')
    return data


class UndercutReport(unittest.TestCase):
    def test_menu_evidence(self):
        for mode in CASES:
            data=sample(mode)
            check_report(data,mode)
            for key in data['trial']:
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    check_report({**data,'trial':{**data['trial'],key:'missing'}},mode)
            for key,bad in [('mode','mixed'),('remainingPids',[11]),('probeHash',''),('runId',''),
                            ('monitorCorePercent',50),('beforeClose',1),('revision','30.0')]:
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    check_report({**data,key:bad},mode)
            for other in CASES:
                if other!=mode:
                    with self.subTest(mode=mode,other=other),self.assertRaises(ValueError):
                        check_report({**data,'trial':sample(other)['trial']},mode)

    def test_bad_annotations(self):
        for mode,delta in [('dovetail',dict(grooveAngle='120')),('dovetail',dict(grooveSide='8,16,21.24')),
                           ('partteeslot',dict(grooveFront='10,40,66')),('teeslot',dict(grooveSide='6,11,16,16,20')),
                           ('partdovetail',dict(draftPair='saved')),('teeslot',dict(draftIssue='G42'))]:
            data=sample(mode)
            data['trial'].update(delta)
            with self.subTest(mode=mode,delta=delta),self.assertRaises(ValueError):
                check_report(data,mode)

    def test_dispatch(self):
        project=Path(__file__).resolve().parents[1]
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp)
            (root/'tests').mkdir()
            for script in ('sw.sh','tests/run_plate.sh','tests/check_undercut.py'):
                shutil.copy2(project/script,root/script)
            for script in ('v1_atlas.py','check_channel.py','check_mixed.py','check_drawing.py','check_overlap_pdf.py'):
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
            for mode in CASES:
                (root/(mode+'.json')).write_text(json.dumps(sample(mode)))
            env=dict(os.environ,PATH=str(root)+os.pathsep+os.environ['PATH'])
            result=subprocess.run(['tests/run_plate.sh',*CASES],cwd=root,env=env,capture_output=True,text=True)
            self.assertEqual(result.returncode,0,result.stderr)
            for mode,(specimen,_) in CASES.items():
                self.assertIn(mode+' V1Atlas p.11 '+specimen,result.stdout)
                self.assertIn('PASS preview only '+specimen+' '+mode,result.stdout)
            # A bad angle must stop the batch before a second CAD trial is requested.
            bad=sample('dovetail')
            bad['trial']['grooveAngle']='120'
            (root/'dovetail.json').write_text(json.dumps(bad))
            result=subprocess.run(['tests/run_plate.sh','dovetail','teeslot'],cwd=root,env=env,
                                  capture_output=True,text=True)
            self.assertNotEqual(result.returncode,0)
            self.assertIn('grooveAngle',result.stderr)
            self.assertNotIn('Running teeslot',result.stdout)
            self.assertEqual(len(list((root/'reports/runs').glob('teeslot-*'))),1)
