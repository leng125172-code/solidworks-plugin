"""Reject false positives and stale results in the A3 title test."""
import unittest
from unittest.mock import patch
from pathlib import Path

from check_title_pdf import check_title, fetch


class TitleEvidence(unittest.TestCase):
    def test_stale_leader_evidence_rejected_before_download(self):
        trial = {"sheetMm":"420x297", "titleAvoidance":"detected-and-placed", "fixtureId":"0"*32}
        with patch("check_title_pdf.check"), patch("check_title_pdf.subprocess.run") as transfer, patch(
                "check_title_pdf.json.loads", return_value={"trial":trial}), patch.object(Path,"read_text",return_value="{}"):
            for stale in (None, "text-only"):
                if stale:
                    trial["leaderZone"] = stale
                with self.assertRaisesRegex(ValueError,"native leader crossing"):
                    fetch(Path("drawing.log"))
            transfer.assert_not_called()

    def verify(self, labels, hit=False):
        with patch('check_title_pdf.words', return_value=labels), patch('check_title_pdf.check_gb_frame'):
            check_title(Path('test.pdf'), hit)

    def test_all_fragments_required(self):
        labels=[('10',(300,215,305,219)),('贯穿',(307,215,315,219)),('TEST-THRU',(300,222,320,227))]
        self.verify(labels)
        for bad in (labels[:2],labels+labels[:1],labels[:2]+[('TEST-THRU',(300,222,320,230.5))],
                    labels[:2]+[('TEST-THRU',(300,224,320,232))],
                    labels[:2]+[('TEST-THRU',(300,224,415,228))]):
            with self.subTest(bad=bad),self.assertRaises(ValueError):
                self.verify(bad)
        with self.assertRaises(ValueError):
            self.verify(labels,True)
        self.verify(labels[:2]+[('TEST-THRU',(300,230,320,233))],True)
