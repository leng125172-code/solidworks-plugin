"""Reject invalid TC-SLOT-02 installed menu receipts without CAD or file transfers."""
from hashlib import sha256
import json
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest

from check_arcslot import check_words
from check_engineer import verify_product
from check_installed_h07 import BY_MODE, check_files


ROOT=Path(__file__).resolve().parents[1]


class ArcSlotMenu(unittest.TestCase):
    def receipt(self,drawing):
        mode='engarcslotdrawing' if drawing else 'engarcslotpart'
        trial=dict(stage='passed',commandIds='51,52,53',fixtureId='c'*32,draftPair='saved',
                   entryPoint='SLDDRW' if drawing else 'SLDPRT',arcslotReopened='3',arcslotSource='unchanged',
                   arcslotReviewButton='available',arcslotDelivery='SLDDRW+PDF',arcslotFormats='default',
                   arcslotSheetMm='210x297',arcslotDatumPrompt='verified',arcslotSavePrompt='verified')
        if drawing:
            trial.update(arcslotInput='unchanged',arcslotInitial='3/0/0',arcslotKeptX='0,75',
                         arcslotRepeat='unchanged',arcslotOpenLock='absent')
        for name,key in BY_MODE[mode].items():
            trial[key]=sha256(name.encode()).hexdigest()
        for prefix in ('arcslotWork','arcslotSaved'):
            trial.update({prefix+k:v for k,v in dict(X='0,75',Y='0,40,60',Views='3',
                          Marks='R40/8/110/330/Through',References='verified').items()})
        return dict(mode=mode,runId='a'*32,status='passed',phase='done',revision='29.5.1',
                    engineerHash='A'*64,probeHash='B'*64,installModule=True,preloaded=False,
                    loaded=True,unloaded=True,exitRequested=True,closed=True,exitOk=True,probeCleanup=True,
                    beforeUnload=0,beforeClose=0,remaining=0,exitCode=0,loadCode=0,unloadCode=0,
                    errorReport=False,eventCheck='clear',monitorCorePercent=2,monitorsBefore=0,
                    remainingPids=[],monitorPids=[],observationSeconds=10,commandIds='51,52,53',
                    detachedAt='2026-12-31T00:00:00+08:00',closeMethod='WM_CLOSE',inputPolicy='dedicated-win10',
                    moduleBeforeLoad=False,templateHash='C'*64,arcslotFilesVerified=True,trial=trial)

    def test_receipts(self):
        for drawing in (False,True):
            row=self.receipt(drawing)
            def verify(d):
                verify_product(d,row['mode'],'A'*64)
            verify(row)
            for key in row['trial']:
                invalid=row['trial'].copy()
                del invalid[key]
                with self.subTest(key=key),self.assertRaises(ValueError):
                    verify(dict(row,trial=invalid))
            for key,value in dict(arcslotWorkMarks='R44/8/110/330/Through',arcslotSavedY='0,60',
                                  arcslotSavedMarks='R40/8/250/330/Through',arcslotInput='changed',
                                  arcslotRepeat='wrong',arcslotDiscard='clean',arcslotCheck='S25',h07Bound='H07',
                                  arcslotIssue='G53',arcslotIssueReturned='verified',arcslotTraceError='COMException',
                                  arcslotDrawingSha256=row['trial']['partHash']).items():
                with self.subTest(key=key),self.assertRaises(ValueError):
                    verify(dict(row,trial={**row['trial'],key:value}))
            for key,value in dict(arcslotFilesVerified=1,probeHash='A'*64,beforeRegister=0,
                                  templateHash='',remainingPids=[1],moduleBeforeLoad=True).items():
                with self.subTest(key=key),self.assertRaises(ValueError):
                    verify({**row,key:value})

    def test_driver_receipt(self):
        code=(ROOT/'sw.sh').read_text().split("<<'PYTHON'\n",1)[1].split('\nPYTHON\n',1)[0]
        with TemporaryDirectory() as tmp:
            path=Path(tmp)/'receipt.json'
            for drawing in (False,True):
                row=self.receipt(drawing)
                for valid in (True,False):
                    if not valid:
                        row['trial']['arcslotSavedReferences']='unverified'
                    path.write_text(json.dumps(row))
                    run=subprocess.run([sys.executable,'-B','-',str(path),row['mode'],row['runId'],'win10'],
                                       cwd=ROOT,input=code,text=True,capture_output=True,timeout=10)
                    self.assertEqual(valid,run.returncode==0,run.stderr)

    def test_files(self):
        for drawing in (False,True):
            row=self.receipt(drawing)
            with TemporaryDirectory() as tmp:
                root=Path(tmp)
                for name in BY_MODE[row['mode']]:
                    (root/name).parent.mkdir(exist_ok=True)
                    (root/name).write_bytes(name.encode())
                check_files(root,row['trial'],row['mode'])
                (root/'demo.SLDPRT').write_bytes(b'changed')
                with self.assertRaises(ValueError):
                    check_files(root,row['trial'],row['mode'])

    def test_printed(self):
        marks=[('R40',(10,15,18,19)),('110°',(20,25,30,29)),('8',(30,35,33,39)),('贯穿',(34,35,40,39))]
        dimensions=[(value,(10*i,50,10*i+6,54))
                    for i,value in enumerate(('0','75','0.00','40','60,0','160','120','15'))]
        words=marks+dimensions
        check_words(words)
        split=[('R',(10,15,12,19)),('40',(13,15,18,19))]+marks[1:]
        check_words(split+dimensions)
        with self.assertRaises(ValueError):
            check_words(marks)
        for i,(value,_) in enumerate(dimensions):
            with self.subTest(omitted=i,value=value),self.assertRaises(ValueError):
                check_words(split+dimensions[:i]+dimensions[i+1:])
        for bad in (words[1:],words+words[:1],words+[('A-A',(1,2,3,4))],
                    marks[:-1]+[('贯穿',(50,65,70,69))]+dimensions,[('R36',(10,15,18,19))]+words[1:]):
            with self.assertRaises(ValueError):
                check_words(bad)

    def test_rotated_width(self):
        from check_arcslot import crosses_label
        label=((0,0),(.8,-.6),10,2,1,.5)
        self.assertTrue(crosses_label((0,-8),(8,2),*label))
        self.assertTrue(crosses_label((4,-3),(4,-3),*label))
        self.assertFalse(crosses_label((0,-6),(1,-5),*label))
        self.assertFalse(crosses_label((12,-9),(16,-12),*label))
        self.assertTrue(crosses_label((4,1.2),(4,2.5),(0,0),(1,0),10,2,1,.5))

    def test_dimension_underline_below_actual_ink(self):
        import pymupdf
        from check_arcslot import ink_depth, crosses_label
        with pymupdf.open() as doc:
            page=doc.new_page()
            page.insert_text((32,52),'8',fontsize=14)
            stream,=page.get_contents()
            raw=page.read_contents()
            doc.update_stream(stream,raw[raw.index(b'BT'):raw.index(b'ET')+2])
            line=page.get_text('dict')['blocks'][0]['lines'][0]
            span=line['spans'][0]
            q=pymupdf.recover_quad(line['dir'],span)
            depth=ink_depth(page,q,span['origin'],line['dir'])
            self.assertLess(depth,2)
            strip=(span['origin'],line['dir'],abs(q.ur-q.ul),span['ascender']*14,depth,.5)
            self.assertFalse(crosses_label((29,55),(50,55),*strip))
            self.assertTrue(crosses_label((29,52),(50,52),*strip))
            self.assertTrue(crosses_label((36,30),(36,62),*strip))
