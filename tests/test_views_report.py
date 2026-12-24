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
