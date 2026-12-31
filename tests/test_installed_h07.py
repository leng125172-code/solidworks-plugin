"""Installed H07 receipt checks. No VM or real transfers."""
from hashlib import sha256
import json
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import check_installed_h07 as h07
from check_engineer import verify_product
from test_h13_callouts import depth, dia, shoulder, word


A4='Pages: 1\nPage size: 595.28 x 841.89 pts (A4)\nPage rot: 0\n'
A3='Pages: 1\nPage size: 1190.55 x 841.89 pts (A3)\nPage rot: 0\n'


class InstalledH07(unittest.TestCase):
    def setUp(self):
        self.files={'demo.SLDPRT':b'part','demo-复核/demo-复核.SLDDRW':b'drawing',
                    'demo-复核/demo-复核.pdf':b'pdf'}
        self.digest=sha256(b'dll').hexdigest().upper()
        self.trial=dict(stage='passed',commandIds='51,52,53',fixtureId='c'*32,entryPoint='SLDPRT',
                        h07Bound='H07',h07Reopened='3',h07Source='unchanged',draftPair='saved',
                        h07ReviewButton='available',h07Formats='default',h07Delivery='SLDDRW+PDF',h07Rim='75,45,15',h07SheetMm='210x297',
                        partHash=sha256(b'part').hexdigest(),h07DrawingSha256=sha256(b'drawing').hexdigest(),
                        h07PdfSha256=sha256(b'pdf').hexdigest())
        for prefix in ('h07Work','h07Saved'):
            self.trial.update({prefix+k:v for k,v in dict(X='0,75',Y='0,45,90',Widths='120',
                XOverrides='0',YOverrides='0',XRefs='E/E+E',YRefs='E/E+S/E+E',
                Views='3',Sections='0',Face='front',
                Marks='D6:THRU,D10:Z10,D15:Z4',References='verified').items()})
        self.row=dict(mode='engh07part',runId='a'*32,status='passed',phase='done',revision='29.5.1',
                      engineerHash=self.digest,probeHash='B'*64,installModule=True,preloaded=False,
                      loaded=True,unloaded=True,exitRequested=True,closed=True,exitOk=True,probeCleanup=True,
                      beforeUnload=0,beforeClose=0,remaining=0,exitCode=0,loadCode=0,unloadCode=0,
                      errorReport=False,eventCheck='clear',monitorCorePercent=2,monitorsBefore=0,
                      remainingPids=[],monitorPids=[],observationSeconds=10,commandIds='51,52,53',
                      detachedAt='2026-12-31T00:00:00+08:00',
                      closeMethod='WM_CLOSE',inputPolicy='dedicated-win10',moduleBeforeLoad=False,
                      templateHash=sha256(b'templates').hexdigest().upper(),h07FilesVerified=True,
                      trial=self.trial)

    def test_installed_session(self):
        verify_product(self.row,h07.MODE,self.digest)
        for key,value in dict(mode='h07part',runId='../bad',probeHash=self.digest,engineerHash='F'*64,
                              closeMethod='forced',inputPolicy='other',moduleBeforeLoad=True,
                              commandIds='41,42,43',inputChanged=False,h07FilesVerified=1,templateHash='',
                              detachedAt='',h13FilesVerified=True,remainingPids=[1],beforeRegister=0,failedAt='close',unloaded=False).items():
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify_product({**self.row,key:value},h07.MODE,self.digest)

    def test_native_receipt(self):
        for key,value in dict(fixtureId='../bad',entryPoint='SLDDRW',h07Bound='H08',h07Reopened='4',
                              h07Source='changed',draftPair='discarded',h07SheetMm='297x210',
                              h07WorkX='0,75,120',h07SavedWidths='',h07SavedY='0,45',
                              h07WorkXRefs='E/',h07SavedYRefs='E/E+E',h07SavedXOverrides='1',
                              h07WorkReferences='',h07SavedMarks='D10,D10,D15,D6,Z4',
                              h07Rim='75,45,10',h07CutMm='4,6,10,15',h07Preview='ok',deliveryBlocked='yes',
                              h07Pilot='ok',h13Bound='12',h07DrawingSha256='A'*64,h07PdfSha256='a'*63,partHash=self.trial['h07PdfSha256']).items():
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify_product(dict(self.row,trial={**self.trial,key:value}),h07.MODE,self.digest)

    def test_both_entries_require_three_views_and_paired_depths_on_each_read(self):
        for mode in (h07.MODE,h07.DRAWING):
            if mode==h07.DRAWING:
                self.drawing_input()
            invalid=dict(h07CutMm='4,6,10,10,15',h07Section='A-A',h07Reopened='4',
                         h07Delivery='SLDDRW',h07ReviewButton='blocked')
            for prefix in ('h07Work','h07Saved'):
                invalid.update({prefix+k:v for k,v in dict(
                    Views='4',Sections='1',Face='rear',Marks='D6:THRU,D10:Z4,D15:Z10',
                    XRefs='E/S',YRefs='E/E+S/E+P',References='').items()})
            for key,value in invalid.items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify_product(dict(self.row,trial={**self.trial,key:value}),mode,self.digest)
                if key in self.trial:
                    with self.subTest(mode=mode,missing=key),self.assertRaises(ValueError):
                        verify_product(dict(self.row,trial={k:v for k,v in self.trial.items() if k!=key}),
                                       mode,self.digest)

    def drawing_input(self):
        self.files['demo.SLDDRW']=b'original'
        self.files[h07.STEM+'.dwg']=b'dwg'
        self.files[h07.STEM+'.dxf']=b'dxf'
        self.trial.update(h07Formats='default/none/DWG/all',h07Delivery='SLDDRW+PDF+DWG+DXF',
                          h07DwgSha256=sha256(b'dwg').hexdigest(),h07DxfSha256=sha256(b'dxf').hexdigest())
        self.trial.update(entryPoint='SLDDRW',h07InputSha256=sha256(b'original').hexdigest(),
                          h07Input='unchanged',h07Initial='3/0/0',h07KeptX='0,75',h07Repeat='unchanged')
        self.row['mode']=h07.DRAWING

    def test_entry_points_are_exclusive(self):
        part=self.trial.copy()
        with self.assertRaises(ValueError):
            verify_product(self.row,h07.DRAWING,self.digest)
        self.drawing_input()
        verify_product(self.row,h07.DRAWING,self.digest)
        with self.assertRaises(ValueError):
            verify_product(self.row,h07.MODE,self.digest)
        for key in self.trial.keys()-part.keys():
            with self.subTest(missing=key),self.assertRaises(ValueError):
                verify_product(dict(self.row,trial={k:v for k,v in self.trial.items() if k!=key}),
                               h07.DRAWING,self.digest)
            with self.subTest(unexpected=key),self.assertRaises(ValueError):
                verify_product(dict(self.row,mode=h07.MODE,trial={**part,key:self.trial[key]}),
                               h07.MODE,self.digest)
        for key,value in dict(entryPoint='SLDPRT',h07InputSha256=part['h07DrawingSha256'],
                              h07Input='changed',h07Initial='6/0/0',h07KeptX='0,75,120',
                              h07Repeat='changed',h07SavedMarks='D10,D10,D15,D6,Z4',
                              h07WorkReferences='').items():
            with self.subTest(invalid=key),self.assertRaises(ValueError):
                verify_product(dict(self.row,trial={**self.trial,key:value}),h07.DRAWING,self.digest)

    def test_page_orientation_and_count(self):
        h07.check_page(A4,'210x297')
        h07.check_page(A3,'420x297')
        for info in (A3,A4.replace('Pages: 1','Pages: 2'),A4.replace('rot: 0','rot: 90'),
                     A4.replace('841.89','830.00'),''):
            with self.assertRaises(ValueError):
                h07.check_page(info,'210x297')

    def test_single_connected_three_row_callout_without_section_caption(self):
        shelf=((0,0),(32,0))
        lines=[shelf]+dia(4,-2.5)+dia(4,2.5)+depth(13,2.5)
        lines+=shoulder(1,7.5)+dia(11,7.5)+depth(20,7.5)
        words=[word(6,-2.5,'6贯穿'),word(6,2.5,'10'),word(16,2.5,'10'),
               word(14,7.5,'15'),word(23,7.5,'4')]
        left=((-18,12),shelf[0])
        right=(shelf[1],(47,21))
        for leader in (left,right):
            h07.check_printed_hole(lines+[leader],words)
        for bad in (lines,lines+[left,right],lines+[left,shelf],lines[:-1]+[right]):
            with self.assertRaises(ValueError):
                h07.check_printed_hole(bad,words)
        for bad in (words+[word(8,50,'A-A')],words+[word(8,50,'B – B')],
                    words+[word(8,50,'贯穿')],words[:-1]+[word(23,7.5,'10')]):
            with self.assertRaises(ValueError):
                h07.check_printed_hole(lines+[left],bad)

    def test_collect_and_reaudit(self):
        self.collect_and_reaudit()

    def test_collect_and_reaudit_drawing(self):
        self.drawing_input()
        self.collect_and_reaudit()

    def collect_and_reaudit(self):
        mode=self.row['mode']
        with TemporaryDirectory() as tmp,patch.object(h07,'ROOT',Path(tmp)),patch.object(h07,'check_pdf') as printed,\
                patch.dict(os.environ,SW_TEST_HOST='win10'),patch.object(h07.subprocess,'run') as scp,\
                patch.object(h07.subprocess,'check_output',return_value=A3) as pdfinfo:
            stage=Path(tmp)/'stage'
            out=stage/'acceptance-id'/mode
            out.mkdir(parents=True)
            (stage/'SWPlateAssistant.dll').write_bytes(b'dll')
            (stage/'templates.json').write_bytes(b'templates')
            self.trial['h07SheetMm']='420x297'
            raw=json.dumps(self.row).encode()
            (out/'result.json').write_bytes(raw)
            folder='reports/runs/'+mode+'-'+self.row['runId']
            (out/'controller.log').write_text('Trial evidence: '+folder+'\n')
            run=Path(tmp)/folder
            run.mkdir(parents=True)
            (run/'output.log').write_bytes(raw)
            fixture=self.trial['fixtureId']
            def transfer(cmd,**kwargs):
                self.assertEqual(cmd[0],'scp')
                name=cmd[-1].relative_to(next(p for p in cmd[-1].parents if p.name==fixture)).as_posix()
                self.assertEqual(cmd[-2],f'win10:AppData/Local/SWOffline/fixtures/{fixture}/{name}')
                cmd[-1].write_bytes(self.files[name])
            scp.side_effect=transfer
            with patch.dict(os.environ,SW_TEST_HOST='win11'),self.assertRaises(ValueError):
                h07.audit(stage,out,fetch=True)
            scp.assert_not_called()
            dest=h07.audit(stage,out,fetch=True)
            printed.assert_called_once_with(b'pdf')
            self.assertEqual(dest,out/fixture)
            self.assertEqual(pdfinfo.call_args.args[0],['pdfinfo',dest/'demo-复核/demo-复核.pdf'])
            self.assertEqual(h07.audit(stage,out),dest)
            with self.assertRaises(ValueError):
                h07.audit(stage,out,fetch=True)
            self.assertEqual(scp.call_count,len(self.files))
            if mode==h07.MODE:
                (dest/'demo.SLDDRW').write_bytes(b'extra')
                with self.assertRaisesRegex(ValueError,'unexpected H07 input'):
                    h07.audit(stage,out)
                (dest/'demo.SLDDRW').unlink()
            for name,content in self.files.items():
                (dest/name).write_bytes(b'wrong')
                with self.assertRaises(ValueError):
                    h07.audit(stage,out)
                (dest/name).write_bytes(content)
            (stage/'templates.json').write_bytes(b'changed')
            with self.assertRaisesRegex(ValueError,'template'):
                h07.audit(stage,out)
            (stage/'templates.json').write_bytes(b'templates')
            (run/'output.log').write_bytes(b'unrelated')
            with self.assertRaisesRegex(ValueError,'run evidence'):
                h07.audit(stage,out)
