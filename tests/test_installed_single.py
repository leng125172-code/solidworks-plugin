"""Synthetic menu receipts for isolated front holes. No live CAD or transfers."""
from hashlib import sha256
import json
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from check_engineer import verify_product
import check_installed_h07 as single
import single_features
import test_installed_h07 as h07


def receipts():
    for site, y, rim, marks, remaining, segments in (
        ('h08','45','105,45,10','D10/D8:THRU,TAPER1:10','0','1'),
        ('h12','15','105,15,14','D8:Z14,D14:Z4,SHOULDER90,TIP118','3.596558','4'),
    ):
        for entry in ('part','drawing'):
            base=h07.InstalledH07()
            base.setUp()
            trial={k.replace('h07',site):v for k,v in base.trial.items()}
            trial[site+'Bound']=site.upper()
            trial[site+'Rim']=rim
            for prefix in (site+'Work',site+'Saved'):
                trial.update({prefix+k:v for k,v in dict(X='0,105',Y='0,'+y+',90',
                    Marks=marks,Remaining=remaining,Segments=segments).items()})
            if entry=='drawing':
                trial['entryPoint']='SLDDRW'
                base.files['demo.SLDDRW']=b'input'
                trial.update({site+k:v for k,v in dict(Input='unchanged',Initial='3/0/0',
                    InputSha256=sha256(b'input').hexdigest(),KeptX='0,105',Repeat='unchanged').items()})
            row=base.row
            row[site+'FilesVerified']=row.pop('h07FilesVerified')
            row.update(mode='eng'+site+entry,trial=trial)
            yield site,row,base.files


class InstalledSingle(unittest.TestCase):
    def test_measured_feature_list(self):
        for site,row,_ in receipts():
            trial=row['trial']
            axis,value=(('axis105_45','Taper 10>8@20') if site=='h08' else
                        ('axis105_15','ConicalShoulder 14>14@4/14>8@7/8>8@14'))
            trial[axis]=value
            item=single_features.feature(row)
            self.assertEqual(item['view'],'main')
            self.assertEqual(item['through'],site=='h08')
            self.assertEqual(len(item['walls']),1 if site=='h08' else 4)
            self.assertEqual(item['walls'][-1]['endMm'],20 if site=='h08' else 16.403442)
            for bad in ({axis:value+'0'},{'axis0_0':value},{site+'SavedRemaining':'7'},
                        {site+'SavedSegments':'2'}):
                with self.assertRaises(ValueError):
                    single_features.feature(dict(row,trial={**trial,**bad}))

    def test_receipts_and_identity(self):
        for site,row,files in receipts():
            mode=row['mode']
            trial=row['trial']
            digest=row['engineerHash']
            self.assertEqual(set(single.BY_MODE[mode]),set(files))
            verify_product(row,mode,digest)
            foreign='h12' if site=='h08' else 'h08'
            for bad in ({site+'FilesVerified':False},{foreign+'FilesVerified':True},
                        {'runId':trial['fixtureId']},{'mode':mode.replace(site,foreign)}):
                with self.subTest(mode=mode,bad=bad),self.assertRaises(ValueError):
                    verify_product({**row,**bad},mode,digest)
            for key in trial:
                with self.subTest(mode=mode,missing=key),self.assertRaises(ValueError):
                    verify_product(dict(row,trial={k:v for k,v in trial.items() if k!=key}),mode,digest)
            bad_fields={site+'Bound':foreign.upper(),foreign+'WorkMarks':trial[site+'WorkMarks'],
                        site+'PdfSha256':trial['partHash'],site+'DwgSha256':'f'*64,
                        site+'InputSha256':trial[site+'DrawingSha256'],site+'KeptX':'0,75',
                        site+'Repeat':'changed',site+'Formats':'default/none/DWG/all',
                        site+'Delivery':'SLDDRW+PDF+DWG+DXF',site+'Preview':'ok'}
            for phase in ('Work','Saved'):
                bad_fields.update({site+phase+k:v for k,v in dict(Marks='D8:THRU',Remaining='-1',
                    Segments='2',Sections='1',Views='4',Face='rear',XRefs='E/S',X='0,75').items()})
            for key,value in bad_fields.items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify_product(dict(row,trial={**trial,key:value}),mode,digest)

    def test_original_pdf_dispatch_and_tampering(self):
        for site,row,files in receipts():
            with self.subTest(mode=row['mode']),TemporaryDirectory() as tmp,patch.object(single,'ROOT',Path(tmp)),\
                    patch.dict(os.environ,SW_TEST_HOST='win10'),patch.object(single,'check_single_pdf') as printed,\
                    patch.object(single.subprocess,'check_output',return_value=h07.A4):
                stage=Path(tmp)/'stage'
                out=stage/'acceptance'/row['mode']
                dest=out/row['trial']['fixtureId']
                (dest/'demo-复核').mkdir(parents=True)
                for name,content in files.items():
                    (dest/name).write_bytes(content)
                (stage/'SWPlateAssistant.dll').write_bytes(b'dll')
                (stage/'templates.json').write_bytes(b'templates')
                folder='reports/runs/'+row['mode']+'-'+row['runId']
                run=Path(tmp)/folder
                run.mkdir(parents=True)
                raw=json.dumps(row).encode()
                (out/'result.json').write_bytes(raw)
                (run/'output.log').write_bytes(raw)
                (out/'controller.log').write_text('Trial evidence: '+folder+'\n')
                self.assertEqual(single.audit(stage,out),dest)
                printed.assert_called_once_with(b'pdf',int(site[1:]))
                for name in files:
                    (dest/name).write_bytes(b'changed')
                    with self.assertRaises(ValueError):
                        single.audit(stage,out)
                    (dest/name).write_bytes(files[name])
                (dest/(single.STEM+'.dxf')).write_bytes(b'unexpected')
                with self.assertRaises(ValueError):
                    single.audit(stage,out)
                printed.assert_called_once()
