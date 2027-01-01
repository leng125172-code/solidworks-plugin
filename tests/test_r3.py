"""R3 controller and exported sheet gates. Unit data never count as installed runs."""
from hashlib import sha256
from pathlib import Path
import tempfile
import unittest

from check_engineer import verify_product
from check_installed_h07 import BY_MODE, STEM, check_files
from check_r3 import R3_MODES, check_print, verify_delivery


class R3Menu(unittest.TestCase):
    def receipt(self,mode):
        drawing=mode.endswith('drawing')
        rear=mode.startswith('engr3rear')
        site='r3rear' if rear else 'r3front'
        views='5' if rear else '4'
        fields=dict(Geometry='verified',Side='Rear' if rear else 'Front',Reopened=views,Source='unchanged',
                    ReviewButton='available',Delivery='SLDDRW+PDF',Formats='default',
                    SheetMm='420x297',DatumPrompt='verified',SavePrompt='verified')
        if drawing:
            fields.update(Input='unchanged',Initial='1/0/0',KeptWidth='90',Repeat='unchanged',OpenLock='absent')
        for phase in ('Work','Saved'):
            fields.update({phase+k:v for k,v in dict(X='0,17',Y='0,26',Views=views,Scale='1:1',
                          Marks='36/22/4-R3',Depth='6/(10)',Section='A/1/988',References='verified',WebDisplay='native').items()})
        trial=dict(stage='passed',entryPoint='SLDDRW' if drawing else 'SLDPRT',draftPair='saved',
                   commandIds='51,52,53',fixtureId='c'*32)
        trial.update({site+k:v for k,v in fields.items()})
        trial.update({key:sha256(name.encode()).hexdigest() for name,key in BY_MODE[mode].items()})
        return {'mode':mode,'runId':'a'*32,'commandIds':'51,52,53','probeHash':'B'*64,
                'inputPolicy':'dedicated-win10','detachedAt':'2027-01-01T00:00:00+08:00','closeMethod':'WM_CLOSE',
                'moduleBeforeLoad':False,'templateHash':'C'*64,site+'FilesVerified':True,'trial':trial}

    def test_required_keys(self):
        self.assertEqual(set(R3_MODES),{'engr3frontpart','engr3frontdrawing','engr3rearpart','engr3reardrawing'})
        for mode in R3_MODES:
            row=self.receipt(mode)
            verify_delivery(row,mode)
            for key in row:
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify_delivery({k:v for k,v in row.items() if k!=key},mode)
            for key in row['trial']:
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify_delivery(dict(row,trial={k:v for k,v in row['trial'].items() if k!=key}),mode)

    def test_installed_gate_and_mutations(self):
        for mode in R3_MODES:
            row=self.receipt(mode)
            row.update(status='passed',phase='done',revision='29.5.1',engineerHash='D'*64,loaded=True,
                       installModule=True,preloaded=False,probeCleanup=True,loadCode=0,unloaded=True,unloadCode=0,
                       beforeUnload=0,beforeClose=0,remaining=0,exitCode=0,monitorCorePercent=1,monitorsBefore=0,
                       exitRequested=True,closed=True,exitOk=True,errorReport=False,eventCheck='clear',
                       remainingPids=[],monitorPids=[],observationSeconds=10)
            def check(data):
                verify_product(data,mode,'D'*64)
            check(row)
            site=mode[3:].removesuffix('part').removesuffix('drawing')
            for key,value in {'notchFilesVerified':True,site+'FilesVerified':1,'revision':'29.5.0',
                              # R187 reported no residual process and a zero exit code.
                              # Either a fault event or a nonempty fault list still vetoes success.
                              'eventCheck':'fault','faults':[{'event':1000,'module':'ntdll.dll','code':'c0000374'}],
                              'inputChanged':False,'moduleBeforeLoad':True,'failedAt':mode,'monitorPids':[3],
                              'inputPolicy':'win11','r3Retained':True,'beforeRegister':0}.items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    check({**row,key:value})
            for key,value in dict(Side='Front' if site=='r3rear' else 'Rear',SavedScale='1:2',
                                  SavedDepth='10/(6)',WorkSection='A/1/989',SavedX='0,35',
                                  SavedWebDisplay='assumed',WorkWebDisplay='',
                                  WorkY='0,37',WorkMarks='36/22/4-R3贯穿',SavedViews='3',
                                  SavedReferences='unknown',Input='changed',KeptWidth='0,17',
                                  Retained='unknown',PdfSha256=row['trial']['partHash']).items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    check(dict(row,trial={**row['trial'],site+key:value}))
            for other in set(R3_MODES)-{mode}:
                with self.assertRaises(ValueError):
                    check(dict(row,trial=self.receipt(other)['trial']))

    def test_source_and_output_files(self):
        for mode in R3_MODES:
            trial=self.receipt(mode)['trial']
            with tempfile.TemporaryDirectory() as tmp:
                folder=Path(tmp)
                expected={'demo.SLDPRT',STEM+'.SLDDRW',STEM+'.pdf'}
                if mode.endswith('drawing'):
                    expected.add('demo.SLDDRW')
                self.assertEqual(set(BY_MODE[mode]),expected)
                for name in expected:
                    (folder/name).parent.mkdir(exist_ok=True)
                    (folder/name).write_text(name,encoding='utf8')
                check_files(folder,trial,mode)
                for name in expected:
                    (folder/name).write_bytes(b'x')
                    with self.assertRaises(ValueError):
                        check_files(folder,trial,mode)
                    (folder/name).write_text(name,encoding='utf8')
                (folder/(STEM+'.extra')).write_bytes(b'x')
                with self.assertRaises(ValueError):
                    check_files(folder,trial,mode)

    def test_native_web_brackets(self):
        from check_r3 import reference_box
        mm=72/25.4
        box=(200-1.75*mm,140-2.55*mm,200+1.75*mm,140+2.55*mm)
        def curve(sign,rise=.6):
            pts=[(200+sign*(1.75+rise*(1-(i/6)**2))*mm,140+i*2.5/6*mm) for i in range(-6,7)]
            return list(zip(pts,pts[1:]))
        a,b=curve(-1),curve(1)
        valid=a+b
        self.assertLess(reference_box(box,valid)[0],box[0])
        self.assertGreater(reference_box(box,[(q,p) for p,q in reversed(valid)])[2],box[2])
        for invalid in ([],a,b,a+b[:-1],a[:4]+a[5:]+b,valid+b[2:3],curve(-1,0)+b,
                        a+curve(1,.32),a+[(b[0][0],b[-1][1])]):
            with self.assertRaises(ValueError):
                reference_box(box,invalid)

    def test_pdf_mark_roles(self):
        width,height=420*72/25.4,297*72/25.4
        names=['90','70','16','36','22','4-R3','0','0','17','26','6','(10)','A-A']
        labels=[(s,(200,80+i*20,220,90+i*20)) for i,s in enumerate(names)]
        # The index 6 at the paper edge cannot stand in for the depth.
        metadata=[('6',(150,2,158,12)),('比例',(980,701,1010,717)),('1:1',(981,730,1007,744))]
        span=90*72/25.4
        line=((210-span/2,91),(210+span/2,91))
        def check(rows,ratio='1:1',lines=(line,)):
            check_print(rows+metadata,lines,ratio,width,height)
        check(labels)
        for i,(text,box) in enumerate(labels):
            for replacement in ([],[(text,box)]*2,[('4-R3贯穿' if text=='4-R3' else '10',box)]):
                with self.subTest(label=text),self.assertRaises(ValueError):
                    check(labels[:i]+replacement+labels[i+1:])
        for rows in (labels+[('2',(52,135,63,148))],labels+[('B-B',(30,125,60,145))],
                     labels[:-2]+[('(10)',labels[2][1]),labels[-1]]):
            with self.assertRaises(ValueError):
                check(rows)
        with self.assertRaises(ValueError):
            check(labels,ratio='2:1')
        with self.assertRaises(ValueError):
            check(labels,lines=())
