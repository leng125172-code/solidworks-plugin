"""Check evidence of the two workflows independently using local fixtures."""
import json
from pathlib import Path
import unittest

from check_mixed import check_pdf, check_report


class MixedReport(unittest.TestCase):
    folder = Path(__file__).resolve().parents[1] / 'reports'

    def test_delivery_evidence(self):
        report = json.loads((self.folder / 'mixed.log').read_text(encoding='utf-8-sig'))
        check_report(report)
        for key in ('switched', 'closedDraft', 'beforeDatum', 'draftDimensions', 'draftDiscard', 'existingOutput',
                    'draftPair', 'draftSource', 'draftReopen', 'source'):
            with self.subTest(key=key), self.assertRaises(ValueError):
                check_report({**report, 'trial': {**report['trial'], key: 'not tested'}})

    def test_swapped_outputs_are_rejected(self):
        for name, with_holes in [('draft.pdf', True), ('combined.pdf', False)]:
            with self.subTest(name=name), self.assertRaises(ValueError):
                check_pdf(self.folder / name, with_holes)
