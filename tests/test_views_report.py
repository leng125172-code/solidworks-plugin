"""Reject incomplete multi-view acceptance reports."""
import json
from pathlib import Path
import unittest

from check_views import verify


class MultiViewReport(unittest.TestCase):
    def test_required_evidence(self):
        root=Path(__file__).resolve().parents[1]/'reports'
        data=json.loads((root/'views.log').read_text(encoding='utf-8-sig'))
        verify(data,'views')
        for key,bad in [('sheetCount','17'),('sideThicknessMm','12'),('isoDimensions','1'),
                        ('isoInitial','2'),('isoReopened','2'),('positions','changed'),('draftSource','changed'),('notesRerun','added')]:
            with self.subTest(field=key), self.assertRaises(ValueError):
                verify({**data, 'trial':{**data['trial'],key:bad}},'views')
        for key,bad in [('exitCode',False),('errorReport',True),('remaining',1),('unloaded',False)]:
            with self.subTest(field=key), self.assertRaises(ValueError):
                verify({**data,key:bad},'views')


class RimEvidence(unittest.TestCase):
    def test_front_and_rear_are_not_interchangeable(self):
        import math
        from collections import Counter
        from unittest.mock import patch
        from check_views import check_rims

        rings=[(-27,13,4),(-10,13,4),(10,13,4),(27,13,4),(-27,-13,5),
               (-27,13,2),(-10,13,2),(10,13,2),(27,13,2),(-27,-13,2)]
        expected={k:Counter({'hidden' if k==(10,13,4) else 'visible':2*math.pi*k[-1]}) for k in rings}
        with patch('check_views.rim_lengths',return_value=expected):
            check_rims(None)
        for key in rings:
            for bad in (Counter(),Counter({'hidden':math.pi*key[-1]}),
                        Counter({'hidden' if key!=(10,13,4) else 'visible':2*math.pi*key[-1]})):
                with self.subTest(key=key,bad=bad), patch('check_views.rim_lengths',
                        return_value={**expected,key:bad}), self.assertRaises(ValueError):
                    check_rims(None)


class ThicknessEvidence(unittest.TestCase):
    def test_change_is_required(self):
        root=Path(__file__).resolve().parents[1]/'reports'
        data=json.loads((root/'stepped.log').read_text(encoding='utf-8-sig'))
        verify(data,'stepped')
        for key,bad in [('updatedThicknessMm','8'),('thicknessReread','15 clean'),
                        ('rearHidden','2'),('axis1','0,12'),('note0','')]:
            with self.subTest(field=key), self.assertRaises(ValueError):
                verify({**data,'trial':{**data['trial'],key:bad}},'stepped')

    def test_stale_duplicate_or_missing_side_label(self):
        from unittest.mock import patch
        from check_views import check_sheet
        for labels in [[],['8'],['12','8'],['12','12']]:
            words=[(s,(353,35,356,40)) for s in labels]
            with self.subTest(labels=labels), patch('check_views.check_hidden'), \
                    patch('check_views.words',return_value=words), self.assertRaisesRegex(ValueError,'side thickness'):
                check_sheet(None,'stepped','12')

    def test_iso_reserves_title_and_side(self):
        from check_views import iso_clearance
        self.assertEqual(iso_clearance([73,135]),(7,7))
        for limits in [[],[65,127],[78,140],[86,122],[69,139]]:
            with self.subTest(limits=limits), self.assertRaises(ValueError):
                iso_clearance(limits)


class NeighborEvidence(unittest.TestCase):
    def test_require_intersection_then_clearance(self):
        from check_views import check_neighbor
        def row(x):
            return [('4',(x,130,x+1.5,134)),('3',(x+5,130,x+6.5,134))]
        check_neighbor(row(282),True)
        check_neighbor(row(260),False)
        for labels,hit in [(row(260),True),(row(282),False),(row(273.6),False),
                           (row(260)[:1],False),(row(260)*2,False)]:
            with self.subTest(labels=labels,hit=hit),self.assertRaises(ValueError):
                check_neighbor(labels,hit)
