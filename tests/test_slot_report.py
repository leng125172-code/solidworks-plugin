import unittest
from check_slots import check_labels


class SlotDisplay(unittest.TestCase):
    def test_missing_duplicate_or_pitch_instead_of_x(self):
        labels=[('80',246,190),('10',60,110),('贯穿',60,100),('8',341,31),
                ('0',85,190),('28',141,190),('52',189,190),('0',76,155),('25',76,105),('50',298,105)]
        def check(rows):
            check_labels([(value,(x,y,x+2,y+3)) for value,x,y in rows])
        check(labels)
        for i,(value,x,y) in enumerate(labels):
            for bad in [[],[labels[i]]*2,[('24',x,y)],[('盲槽',x,y)]]:
                with self.subTest(removed=value,replacement=bad),self.assertRaises(ValueError):
                    check(labels[:i]+bad+labels[i+1:])

    def test_geometry_and_leader(self):
        from check_slots import check_geometry
        rails=[[(x,85),(x,125)] for x in [156,176]]
        left=[(61,122),(111,89)]
        right=[(61,122),(210,86)]
        check_geometry(rails+[left],10)
        for lines,width in [(rails+[right],10),(rails+[left],12),(rails+[left,right],10),
                            (rails,10),(rails[:1]+[left],10)]:
            with self.subTest(lines=lines,width=width), self.assertRaises(ValueError):
                check_geometry(lines,width)

    def test_mixed_slot_evidence(self):
        import json
        from pathlib import Path
        from check_slots import verify
        report=Path(__file__).resolve().parents[1]/'reports'/'slotmix.log'
        data=json.loads(report.read_text(encoding='utf-8-sig'))
        verify(data,'slotmix')
        for key,value in [('axis1','0,15,35'),('axis1','0,15,35,35,50'),('leaderX','65'),('linkedSlot','10->10'),
                          ('slotRepeat','changed'),('slotHoles','1X<MOD-DIAM>6THRU')]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                verify({**data,'trial':{**data['trial'],key:value}},'slotmix')

    def test_frame_duplicate_layer(self):
        from check_mixed import check_gb_frame
        fields=[(s,(320+i*12,240,330+i*12,243)) for i,s in
                enumerate(('材质','重量','比例','“图样名称”','“图样代号”'))]
        check_gb_frame(fields)
        for entry in fields:
            s,(x,y,u,v)=entry
            for broken in [fields+[(s,(x+5,y+5,u+5,v+5))],[e for e in fields if e!=entry]]:
                with self.subTest(field=s), self.assertRaises(ValueError):
                    check_gb_frame(broken)

class DualSlotTests(unittest.TestCase):
    def test_slot_elbow(self):
        from check_slots import check_slot_clearance
        rail=[(62.03,108.65),(62.03,115)]
        def shelf(y):
            return [(38.93,y),(62.7,y)]
        leader=[(62.7,104.38),(110,87)]
        self.assertAlmostEqual(check_slot_clearance([rail,shelf(104.38),leader]),4.27)
        for other in [[],[leader,leader],[[(63,104.38),(110,87)]],[[(62.7,104.38),(140,87)]]]:
            with self.assertRaises(ValueError):
                check_slot_clearance([rail,shelf(104.38)]+other)
        for bad in [[rail,shelf(110.38)],[rail,shelf(108.4)],[rail],[shelf(104.38)]]:
            with self.assertRaises(ValueError):
                check_slot_clearance(bad+[[bad[-1][-1],(110,87)]])

    def test_independent_rails(self):
        from check_slots import check_geometry
        left=[(61,110),(110,87)]
        horizontal=[[(116,y),(140,y)] for y in (115,135)]
        vertical=[[(x,85),(x,125)] for x in (154,178)]
        check_geometry(horizontal+vertical+[left],12,True)
        for edges in [horizontal[:1]+vertical, horizontal+vertical[:1], horizontal*2+vertical,
                      horizontal+[[(x,85),(x,125)] for x in (156,176)],
                      [[(116,y),(140,y)] for y in (113,137)]+vertical]:
            with self.assertRaises(ValueError):
                check_geometry(edges+[left],12,True)

    def test_shared_coordinates(self):
        from check_slots import check_labels
        labels=[('80',164,30),('8',339,29),('12',161,41),('贯穿',165,41),
                ('10',58,127),('贯穿',58,120),('2x6贯穿',40,106)]
        labels.extend((s,x,190) for s,x in zip(['0','15','27','40'],[84,114,138,164]))
        labels.extend((s,278,y) for s,y in zip(['0','15','35','50'],[153,123,83,53]))
        def check(rows):
            check_labels([(s,(x,y,x+2,y+3)) for s,x,y in rows],True,12,True)
        check(labels)
        for i in range(len(labels)):
            for changed in [[],[labels[i]]*2]:
                with self.assertRaises(ValueError):
                    check(labels[:i]+changed+labels[i+1:])

    def test_slot_previews(self):
        from pathlib import Path
        import tempfile, shutil, subprocess
        from hole_preview import preview
        if not all(shutil.which(name) for name in ('gs','pdfunite','pdfinfo')):
            self.skipTest('optional PDF preview tools')
        with tempfile.TemporaryDirectory() as temp:
            for name in ('partslots.pdf','partslots-12.pdf'):
                source=Path(temp)/name
                shutil.copyfile(Path(__file__).resolve().parents[1]/'reports'/name,source)
                self.assertRegex(subprocess.check_output(['pdfinfo',preview(source)],text=True),r'Pages:\s+4\b')

    def test_slot_part_entry(self):
        import json
        from pathlib import Path
        from check_slots import verify
        path=Path(__file__).resolve().parents[1]/'reports'/'partslots.log'
        report=json.loads(path.read_text(encoding='utf-8-sig'))
        verify(report,'partslots')
        for key in ('entryPoint','slotSource','draftDiscard','linkedSlot','fixedHorizontal',
                    'holeScales','slotRepeat','styleHeights','axis0','axis1','draftReopen'):
            with self.subTest(key=key), self.assertRaises(ValueError):
                verify({**report,'trial':{**report['trial'],key:'bad'}},'partslots')
        with self.assertRaises(ValueError):
            verify({**report,'probeCleanup':False},'partslots')

    def test_independent_reopen(self):
        import json
        from pathlib import Path
        from check_slots import verify
        path=Path(__file__).resolve().parents[1]/'reports'/'dualslot.log'
        report=json.loads(path.read_text(encoding='utf-8-sig'))
        verify(report,'dualslot')
        for key,bad in [('slotCount','1'),('fixedHorizontal','12'),('linkedSlot','10->10'),
                        ('axis0','0,15,27,41'),('axis1','0,15,35,35,50'),('sheetCount','12'),
                        ('draftDiscard','dirty'),('slotRepeat','changed')]:
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify({**report,'trial':{**report['trial'],key:bad}},'dualslot')

    def test_offset_rails_reject_center_drift(self):
        from check_slots import check_geometry
        fixed=[[(116,y),(140,y)] for y in (115,135)]+[[(61,105),(111,89)]]
        for width in (10,12):
            def rails(center):
                return [[(x,85),(x,125)] for x in (center-width,center+width)]
            check_geometry(fixed+rails(196),width,dual=True,offset=True)
            for shifted in (166,194,198):
                with self.subTest(width=width,center=shifted),self.assertRaises(ValueError):
                    check_geometry(fixed+rails(shifted),width,dual=True,offset=True)

    def test_offset_model_and_drawing_must_agree(self):
        import json
        from pathlib import Path
        from check_slots import verify
        data=json.loads((Path(__file__).resolve().parents[1]/'reports'/'offsetslot.log').read_text(encoding='utf-8-sig'))
        verify(data,'offsetslot')
        centers=data['trial']['offsetModel']
        for key,value in [('offsetModel',centers.replace('15.000','16.000',1)),
                          ('offsetModel',centers.split('|',1)[1]),('axis0','0,15,27,56')]:
            with self.subTest(key=key,value=value),self.assertRaises(ValueError):
                verify({**data,'trial':{**data['trial'],key:value}},'offsetslot')

    def test_parallel_separate_widths(self):
        from check_slots import check_geometry
        def verify(xs,tip=(110,125)):
            edges=[[(x,85),(x,125)] for x in xs]
            check_geometry(edges+[[(61,120),tip]],12,dual=True,offset=True,parallel=True)
        verify([130,150,184,208])
        for xs in ([128,152,186,206],[130,150,186,206],[130,150,184],[130,150,184,208,208]):
            with self.subTest(xs=xs),self.assertRaises(ValueError):
                verify(xs)
        for tip in ((110,85),(116,125),(128,125)):
            with self.subTest(tip=tip),self.assertRaises(ValueError):
                verify([130,150,184,208],tip)

    def test_parallel_side_silhouettes(self):
        from check_slots import check_parallel_side
        edges=[[(332,y),(348,y)] for y in (75,79,85,91,119,125,131,135)]
        extra=[[(332,y),(348,y)] for y in (73,137)]
        check_parallel_side(edges,10)
        check_parallel_side(edges+extra,12)
        for bad,w in [([],10),(edges,12),(edges+extra,10),(edges[1:]+extra,12)]:
            with self.subTest(edges=bad,width=w),self.assertRaises(ValueError):
                check_parallel_side(bad,w)

    def test_three_slots(self):
        from check_slots import check_geometry, check_parallel_side
        def verify(xs):
            lines=[[(x,85),(x,125)] for x in xs]+[[(61,120),(110,125)]]
            check_geometry(lines,12,dual=True,offset=True,parallel=True,triple=True)
        verify([130,150,184,208,224,240])
        for xs in ([130,150,184,208],[130,150,186,206,224,240],[130,150,184,208,222,242]):
            with self.assertRaises(ValueError):
                verify(xs)
        edges=[[(332,y),(348,y)] for y in (73,75,79,85,91,119,125,131,135,137,77,133)]
        check_parallel_side(edges,12,True)
        with self.assertRaises(ValueError):
            check_parallel_side(edges[:-1],12,True)

    def test_width_line_gap(self):
        from check_slots import check_width_spacing
        lines=[]
        for x,u in [(130,150),(184,208),(224,240)]:
            lines.extend([[(x-6,45),(x,45)],[(x,45),(u,45)],[(u,45),(u+6,45)]])
        self.assertEqual(check_width_spacing(lines,12),4)
        lines[5][1]=(219,45)
        with self.assertRaises(ValueError):
            check_width_spacing(lines,12)

    def test_staggered_width_lines(self):
        from check_slots import check_width_spacing
        def edges(mid,right):
            for x,u,y in [(130,150,45),(184,208,mid),(218,234,right)]:
                yield [(x-6.35,y),(x,y)]
                yield [(x,y),(u,y)]
                yield [(u,y),(u+6.35,y)]
        for rows in [(39.5,45),(45,39.5)]:
            self.assertEqual(check_width_spacing(edges(*rows),12,True),5.5)
        for rows in [(45,45),(39,39),(45,44.5)]:
            with self.assertRaises(ValueError):
                check_width_spacing(edges(*rows),12,True)

    def test_slotguard_requires_both_failures_and_no_export(self):
        from check_slots import verify
        data=dict(mode='slotguard',revision='29.5.1',phase='done',status='passed',
                  exitOk=True,exitRequested=True,closed=True,loaded=True,unloaded=True,
                  exitCode=0,remaining=0,loadCode=0,unloadCode=0,errorReport=False,
                  observationSeconds=10,probeCleanup=True,eventCheck='clear',monitorPids=[],remainingPids=[])
        trial=dict(stage='passed',blocked='S17',existing='S16-unchanged',reviewTargets='2',noExport='true')
        verify(dict(data,trial=trial),'slotguard')
        for field in trial:
            with self.subTest(field=field),self.assertRaises(ValueError):
                verify(dict(data,trial={**trial,field:'invalid'}),'slotguard')

    def test_overall_clearance(self):
        from check_slots import check_overall_clearance
        def verify(top):
            return check_overall_clearance([((86,34),(246,34))],
                [('12',(191,top,194,39)),('贯穿',(195,35,202,39))])
        self.assertEqual(verify(35),1)
        for top in (34.6,34.75,33,41):
            with self.assertRaises(ValueError):
                verify(top)
