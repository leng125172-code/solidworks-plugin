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
