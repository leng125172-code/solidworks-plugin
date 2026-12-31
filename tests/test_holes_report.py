"""Missing external evidence or an untested guard must fail the report."""
import json
from pathlib import Path
import unittest

from check_holes import check, check_sheet, check_outlines, check_restart, check_a4, check_a4_edges
from check_mixed import check_pdf, check_gb_frame, words


class HoleEvidence(unittest.TestCase):
    folder=Path(__file__).resolve().parents[1]/'reports'

    def test_manual_shift_in_pdf(self):
        from check_repeat import compare_positions
        items=words(self.folder/'holes.pdf')
        def move(label,delta):
            return [(s,(x,y+delta,u,v+delta) if s==label else (x,y,u,v)) for s,(x,y,u,v) in items]
        shifted=move('80',6)
        compare_positions(items,shifted)
        with self.assertRaises(ValueError):
            compare_positions(items,items)
        with self.assertRaises(ValueError):
            compare_positions(items,move('80',-6))
        with self.assertRaises(ValueError):
            compare_positions(move('40',.2),shifted)
        with self.assertRaises(ValueError):
            compare_positions(items,[item for item in shifted if item[0]!='50'])

    def test_hole_detail_pages(self):
        import shutil, subprocess, tempfile
        from hole_preview import preview
        if not all(shutil.which(tool) for tool in ('gs','pdfunite','pdftotext','pdfinfo')):
            self.skipTest('optional review tools')
        with tempfile.TemporaryDirectory() as tmp:
            source=Path(tmp)/'holes.pdf'
            shutil.copyfile(self.folder/source.name,source)
            review=preview(source)
            info=subprocess.check_output(['pdfinfo','-f','1','-l','7',review],text=True)
            sizes=[line.split('size:')[1].strip() for line in info.splitlines() if ' size:' in line and line.startswith('Page')]
            self.assertEqual(len(sizes),7)
            self.assertEqual(len(set(sizes)),1)
            pages=subprocess.check_output(['pdftotext',review,'-'],text=True).split('\f')
            self.assertEqual(len(pages[:-1]),7)
            self.assertEqual(''.join(pages[4].split()),'5贯穿6x3贯穿')
            self.assertEqual(sorted(map(int,pages[5].split())),[0,20,25,30,35,40,45])
            self.assertEqual(sorted(map(int,pages[6].split())),[0,20,25,30,35,40,45,50])
            self.assertEqual(source.read_bytes(),(self.folder/source.name).read_bytes())

    def test_screen_views(self):
        import shutil, tempfile
        from hole_preview import preview
        try:
            from hole_screen import screen, FONT, PdfReader
        except ModuleNotFoundError as exc:
            self.skipTest(str(exc))
        if not FONT.is_file() or not all(shutil.which(t) for t in ('gs','pdfunite')):
            self.skipTest('optional screen tools')
        with tempfile.TemporaryDirectory() as tmp:
            source = Path(tmp)/'holes.pdf'
            shutil.copyfile(self.folder/source.name, source)
            target = screen(source, preview(source))
            reader = PdfReader(target)
            pages = reader.pages
            self.assertEqual([reader.get_destination_page_number(item) for item in reader.outline],list(range(7)))
            links = [ref.get_object() for ref in pages[0]['/Annots']]
            self.assertEqual([reader.get_page_number(link['/Dest'][0].get_object()) for link in links],list(range(1,7)))
            self.assertTrue(all(link['/Dest'][1]=='/Fit' for link in links))
            self.assertEqual(len(pages), 7)
            self.assertEqual(sum(op == b'W' for _, op in pages[0].get_contents().operations), 3)
            for label in ('主视图','侧视图','轴测图'):
                self.assertIn(label, pages[0].extract_text())
            self.assertEqual(source.read_bytes(), (self.folder/source.name).read_bytes())

    def test_a4_selection_origin(self):
        saved=json.loads((self.folder/'a4part.log').read_text(encoding='utf-8-sig'))
        trial=dict(saved['trial'],paperChoice='factory-A4')
        record=dict(saved,mode='a4auto',closeMethod='SC_CLOSE',beforeClose=0,detachedAt='detached',trial=trial)
        with self.assertRaises(ValueError):
            check(record,'a4auto')
        del trial['savedDefault']
        check(record,'a4auto')
        for key,value in [('paperChoice','explicit-A3'),('sheetMm','420x297'),('holeScales','2/2/0.8')]:
            with self.subTest(key=key),self.assertRaises(ValueError):
                check(dict(record,trial=dict(trial,**{key:value})),'a4auto')

    def test_compare_requires_run_and_pdf_binding(self):
        import tempfile
        from compare_a4 import compare
        saved=json.loads((self.folder/'a4part.log').read_bytes())
        record=dict(saved,mode='a4auto',closeMethod='SC_CLOSE',beforeClose=0,detachedAt='detached',
                    trial=dict(saved['trial'],paperChoice='factory-A4'))
        del record['trial']['savedDefault']
        with tempfile.TemporaryDirectory() as tmp:
            folder=Path(tmp)
            (folder/'output.log').write_text(json.dumps(record))
            (folder/'a4auto.json').write_text('{}')
            (folder/'a4auto.pdf').write_bytes(b'wrong PDF')
            with self.assertRaisesRegex(ValueError,'A4 binding'):
                compare(folder)
            self.assertFalse((folder/'R1-vs-native.pdf').exists())

    def test_a4(self):
        import tempfile, subprocess
        from check_slots import segments
        report=json.loads((self.folder/'a4part.log').read_text(encoding='utf-8-sig'))
        check(report,'a4part')
        for key in ('savedDefault','sheetMm','holeScales','styleDimensions','draftSource','draftReopen'):
            with self.subTest(key=key),self.assertRaises(ValueError):
                check({**report,'trial':{**report['trial'],key:'missing'}},'a4part')
        path=self.folder/'a4part.pdf'
        check_a4(path)
        with self.assertRaises(ValueError):
            check_a4(self.folder/'holes.pdf')
        with tempfile.TemporaryDirectory() as tmp:
            svg=Path(tmp)/'sheet.svg'
            subprocess.run(['pdftocairo','-svg',path,svg],check=True)
            solid=list(segments(svg))
            dashed=list(segments(svg,dashed=True))
            for i,(a,b) in enumerate(dashed):
                if 178<a[0]<180 and 186<b[0]<188 and 60<a[1]<90:
                    with self.assertRaises(ValueError):
                        check_a4_edges(solid,dashed[:i]+dashed[i+1:])

    def test_restart(self):
        def load(mode):
            return json.loads((self.folder/(mode+'.log')).read_text(encoding='utf-8-sig'))
        saved,loaded=load('profilesave'),load('profileload')
        check_restart(saved,loaded)
        check(loaded,'profileload')
        check_sheet(self.folder/'profileload.pdf',precise=True)
        for key,value in [('process',saved['process']),('startedAt',saved['startedAt']),
                          ('runId',saved['runId']),('probeHash','a'*64),('profileId','a'*32),
                          ('profileHash','b'*64),('remainingPids',[42]),('probeCleanup',False)]:
            with self.subTest(key=key),self.assertRaises(ValueError):
                check_restart(saved,{**loaded,key:value})
        for row in (saved,loaded):
            damaged={**row,'trial':{**row['trial'],'savedDefault':'GB-A3'}}
            with self.assertRaises(ValueError):
                check_restart(damaged,loaded) if row is saved else check_restart(saved,damaged)

    def test_part_entry(self):
        report=json.loads((self.folder/'frompart.log').read_text(encoding='utf-8-sig'))
        check(report,'frompart')
        check_sheet(self.folder/'frompart.pdf')
        for key in ('partCoordinateGuard','entryPoint','titleOverflow','titleRefresh','titleFiles','titleReopened','titleMissing','styleHeights','styleDimensions','draftDiscard','draftSource','draftReopen','holeScales','isoReopened','positions'):
            with self.subTest(key=key),self.assertRaises(ValueError):
                check({**report,'trial':{**report['trial'],key:'missing'}},'frompart')
        for key,bad in [('longName','oldName'),('updatedName','longName'),('wideCode','updatedCode')]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                check({**report,'trial':{**report['trial'],key:report['trial'][bad]}},'frompart')
        with self.assertRaises(ValueError):
            check(report,'holes')
        with self.assertRaises(ValueError):
            check({**report,'probeCleanup':False},'frompart')

    def test_title_fields(self):
        items=words(self.folder/'frompart.pdf')
        title=next(row for row in items if row[0]=='孔板')
        code=next(row for row in items if row[0]=='PL-008')
        other=[row for row in items if row not in (title,code)]
        for wrong in ([title],[title,code,code],[title,code,('BASE',title[1])],
                      [('孔板',code[1]),('PL-008',title[1])]):
            with self.subTest(wrong=wrong),self.assertRaises(ValueError):
                check_gb_frame(other+wrong,mapped=True)

    def test_precision(self):
        report=json.loads((self.folder/'precision.log').read_text(encoding='utf-8-sig'))
        check(report,'precision')
        check_sheet(self.folder/'precision.pdf',precise=True)
        for key,value in [('roundedCount','2'),('fractionalText','8.13/30.13/30.38'),
                          ('reducedText','8.125/30.125/30.375')]:
            with self.subTest(key=key),self.assertRaises(ValueError):
                check({**report,'trial':{**report['trial'],key:value}},'precision')
        with self.assertRaises(ValueError):
            check_sheet(self.folder/'frompart.pdf',precise=True)

    def test_large_part(self):
        report=json.loads((self.folder/'largepart.log').read_text(encoding='utf-8-sig'))
        check(report,'largepart')
        check_sheet(self.folder/'largepart.pdf',large=True)
        with self.assertRaises(ValueError):
            check(report,'frompart')
        with self.assertRaises(ValueError):
            check({**report,'trial':{**report['trial'],'holeScales':'2/2/0.8'}},'largepart')
        with self.assertRaises(ValueError):
            check_sheet(self.folder/'frompart.pdf',large=True)

    def test_guards(self):
        report=json.loads((self.folder/'holes.log').read_text(encoding='utf-8-sig'))
        # Historical trials only exercised the direct validator. Supply the new
        # field on a copy solely to test the report contract, never as evidence.
        without_menu={k:v for k,v in report['trial'].items() if k!='countReview'}
        with self.assertRaisesRegex(ValueError,'reopened count menu'):
            check(dict(report,trial=without_menu))
        without_menu.pop('missingReviewAll',None)
        report=dict(report,trial=dict(without_menu,countReview='H10 7 readonly'))
        with self.assertRaisesRegex(ValueError,'all callouts removed menu'):
            check(report)
        report=dict(report,trial=dict(report['trial'],missingReviewAll='H42 7 readonly'))
        check(report)
        for key in ('missingReviewAll','countReview','notesRerun','countChange','changedDrawing','draftReopen','fixtureId','draftPair','positions','sheetCount',
                    'sideThicknessMm','isoInitial','isoReopened','isoDimensions','holeScales'):
            with self.subTest(key=key), self.assertRaises(ValueError):
                check({**report,'trial':{**report['trial'],key:'missing'}})
        for key,value in [('errorReport',True),('exitCode',False),('unloaded',False),('remaining',1)]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                check({**report,key:value})

    def test_projection_scale(self):
        edges=[]
        for left,right in [(86,246),(345,361)]:
            edges.extend([((x,55),(x,155)) for x in (left,right)])
            edges.extend([((left,y),(right,y)) for y in (55,155)])
        check_outlines(edges)
        for bad in (edges[:4],edges[4:], [((x/4,y/4),(u/4,v/4)) for (x,y),(u,v) in edges]):
            with self.assertRaises(ValueError):
                check_outlines(bad)

    def test_native_notes_required(self):
        check_sheet(self.folder/'holes.pdf',existing=True)
        with self.assertRaisesRegex(ValueError,'PDF dimension text size'):
            check_sheet(self.folder/'holes.pdf')
        with self.assertRaisesRegex(ValueError,'PDF dimension text size'):
            check_sheet(self.folder/'frompart.pdf',existing=True)
        with self.assertRaises(ValueError):
            check_pdf(self.folder/'legacy-single-view/draft.pdf')
