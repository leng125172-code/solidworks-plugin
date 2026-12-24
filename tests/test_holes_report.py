"""Missing external evidence or an untested guard must fail the report."""
import json
from pathlib import Path
import unittest

from check_holes import check
from check_mixed import check_pdf


class HoleEvidence(unittest.TestCase):
    folder=Path(__file__).resolve().parents[1]/'reports'

    def test_guards(self):
        report=json.loads((self.folder/'holes.log').read_text(encoding='utf-8-sig'))
        check(report)
        for key in ('notesRerun','countChange','changedDrawing','draftReopen','fixtureId','draftPair'):
            with self.subTest(key=key), self.assertRaises(ValueError):
                check({**report,'trial':{**report['trial'],key:'missing'}})
        for key,value in [('errorReport',True),('exitCode',False),('unloaded',False),('remaining',1)]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                check({**report,key:value})

    def test_native_notes_required(self):
        check_pdf(self.folder/'holes.pdf')
        with self.assertRaises(ValueError):
            check_pdf(self.folder/'draft.pdf')
