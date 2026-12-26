import json
import math
from pathlib import Path
import unittest

from check_window import check_side,verify,check_labels,check_geometry,check_rear_leader


class WindowProof(unittest.TestCase):
    def test_counterbore_projection(self):
        solid=[((345,55),(361,55)),((345,155),(361,155)),
               ((345,55),(345,155)),((361,55),(361,155))]
        hidden=[((345,y),(361,y)) for y in (73,81,129,137,79,91,99,111,119,131)]
        for y in (75,95,115,135):
            hidden.extend([((345,y),(351,y)),((355,y),(361,y))])
        for y in (75,115):
            hidden.extend([((351,y),(351,y+10)),((351,y+10),(351,y+20)),
                           ((355,y),(355,y+20))])
        check_side(solid,hidden+hidden[:1],'partpanel',4)
        for visible,dashes,r in [
                (solid,hidden,5),(solid,hidden[:-1],4),
                (solid,hidden[:-1]+[((354,115),(354,135))],4),
                (solid,hidden+[((351,75),(355,75))],4),
                (solid+hidden[:1],hidden[1:],4),(solid[:-1],hidden,4)]:
            with self.subTest(lines=dashes[-1],r=r),self.assertRaises(ValueError):
                check_side(visible,dashes,'partpanel',r)

    def test_new_drawing_evidence(self):
        folder=Path(__file__).resolve().parents[1]/'reports'
        for mode in ('partwindow','partpanel'):
            report=json.loads((folder/f'{mode}.log').read_text(encoding='utf-8-sig'))
            verify(report,mode)
            for key in ('entryPoint','holeScales','styleHeights','styleDimensions','windowSource',
                        'draftSource','draftDiscard','linkedWindow','changedAxis0','changedAxis1',
                        'draftReopen','slotRepeat','isoReopened','sheetCount','existingOutput'):
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify({**report,'trial':{**report['trial'],key:'missing'}},mode)
            with self.assertRaises(ValueError):
                verify({**report,'remainingPids':[1]},mode)

    def test_regression(self):
        report=json.loads((Path(__file__).resolve().parents[1]/'reports/window.log').read_text(encoding='utf-8-sig'))
        verify(report)
        for key,bad in [('changedAxis0','0,15,26,54,65'),('changedAxis1','0,8,42,50'),
                        ('radiusAngle','1'),('linkedWindow','R4->R4'),('windowLabel','4-R4'),('draftSource','modified'),
                        ('axis0','0,15,30,50,65'),('slotRepeat','changed'),('sheetCount','15')]:
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify({**report,'trial':{**report['trial'],key:bad}})
        for key,bad in [('eventCheck','unknown'),('exitCode',1),('probeCleanup',False),
                        ('monitorPids',[1]),('remainingPids',[1]),('errorReport',True)]:
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify({**report,key:bad})

    def test_panel(self):
        report=json.loads((Path(__file__).resolve().parents[1]/'reports/panel.log').read_text(encoding='utf-8-sig'))
        verify(report,'panel')
        notes=report['trial']['panelNotes']
        for key,bad in [('panelNotes',notes.replace('REAR','')),('panelNotes',notes.replace('2X','4X')),
                        ('panelNotes',notes.replace('DEPTH>3','DEPTH>4')),('sheetCount','17'),
                        ('draftReopen','16'),('changedAxis1','0,8,15,35,42,50')]:
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify({**report,'trial':{**report['trial'],key:bad}},'panel')

    def test_rear_leader(self):
        def sample(x):
            return [((224,79),(x,44)),((x,44),(295,44))]
        check_rear_leader(sample(262))
        for bad in (sample(255),sample(262)[:1],sample(262)*2):
            with self.assertRaises(ValueError):
                check_rear_leader(bad)

    def test_panel_labels(self):
        rows=[('80',165,28),('8',340,28),('6贯穿',45,118),('4-R4',160,96),('贯穿',168,96),
              ('2x6贯穿',31,35),('10',42,39),('3',49,39),('2x6贯穿',268,39),
              ('反面',263,44),('10',285,44),('3',293,44)]
        rows.extend((v,84+i*30,190) for i,v in enumerate(['0','15','26','54','65']))
        rows.extend((v,278,153-i*16) for i,v in enumerate(['0','9','15','25','35','41','50']))
        def check(items):
            check_labels([(s,(x,y,x+3,y+4)) for s,x,y in items],4,True)
        check(rows)
        with self.assertRaises(ValueError):
            check([(s,x,102 if y==96 else y) for s,x,y in rows])
        for i in range(len(rows)):
            with self.subTest(i=i),self.assertRaises(ValueError):
                check(rows[:i]+rows[i+1:])

    def test_window_labels(self):
        rows=[('80',165,28),('8',340,28),('2x6贯穿',45,118),('4-R4',160,100),('贯穿',168,100)]
        rows.extend((v,84+i*30,190) for i,v in enumerate(['0','15','26','54','65']))
        rows.extend((v,278,153-i*24) for i,v in enumerate(['0','9','35','41','50']))
        def check(items):
            check_labels([(s,(x,y,x+3,y+4)) for s,x,y in items],4)
        check(rows)
        for i,(s,x,y) in enumerate(rows):
            for changed in [[],[rows[i]]*2,[('R5',x,y)]]:
                with self.subTest(label=s),self.assertRaises(ValueError):
                    check(rows[:i]+changed+rows[i+1:])

    def test_window_geometry(self):
        lines=[]
        for sign in (-1,1):
            x=166+sign*28
            y=105+sign*32
            lines.extend([[(x,81),(x,129)],[(146,y),(186,y)]])
            for direction in (-1,1):
                arc=[(166+sign*(20+8*math.cos(i*math.pi/32)),
                      105+direction*(24+8*math.sin(i*math.pi/32))) for i in range(17)]
                lines.extend(zip(arc,arc[1:]))
        check_geometry(lines,4)
        for invalid in (lines[1:],lines[:-10],lines+lines[:1]):
            with self.assertRaises(ValueError):
                check_geometry(invalid,4)
        with self.assertRaises(ValueError):
            check_geometry(lines,5)
