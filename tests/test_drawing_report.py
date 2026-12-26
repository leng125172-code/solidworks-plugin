"""Exercise rejection paths using the latest successful local fixture."""
import json
import unittest
from pathlib import Path
from check_drawing import check


class DrawingReport(unittest.TestCase):
    def setUp(self):
        self.report = json.loads((Path(__file__).resolve().parents[1] /
                                  "reports/drawing.log").read_text(encoding="utf-8-sig"))

    def test_real_report(self):
        check(self.report)

    def test_reject_false_success(self):
        for key, bad in (("exitCode", None), ("exitCode", False), ("exitCode", 7),
                         ("errorReport", True), ("remaining", 1), ("loaded", False),
                         ("eventCheck", "unknown"), ("monitorPids", [123]), ("probeCleanup", False),
                         ("monitorCorePercent", 50), ("monitorCorePercent", False),
                         ("unloaded", False), ("observationSeconds", 1)):
            with self.subTest(field=key, value=bad), self.assertRaises(ValueError):
                check({**self.report, key: bad})

    def test_reject_drawing_errors(self):
        for key, bad in (("half12_1", "1 11"), ("half12LineGapMm", "0"),
                         ("half10OrdinateMm", "0,0,30,30"), ("verticalCode", "3"),
                         ("resolvedText", "1"), ("resolvedLines", "1"), ("overlapText", "0"),
                         ("outsideSheet", "none"), ("sheetBoundsRestored", "no"),
                         ("noRoom", "failed"), ("attempts", "11"), ("textDeltaMm", "0"), ("movePersisted", "no")):
            with self.subTest(field=key), self.assertRaises(ValueError):
                check({**self.report, "trial": {**self.report["trial"], key: bad}})
