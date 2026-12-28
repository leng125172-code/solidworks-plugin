import unittest
from hashlib import sha256
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

from bore_archive import bindings, check_file, FILES, LEGACY


class SnapshotTests(unittest.TestCase):
    def setUp(self):
        self.data = dict(runId="a"*32, probeHash="b"*64, probeCleanup=True,
                         monitorPids=[], monitorsBefore=0, monitorCorePercent=1,
                         startedAt="2026-12-28T09:22:00+08:00",
                         trialEnded="2026-12-28T09:30:00+08:00",
                         trial={k: sha256(k.encode()).hexdigest() for k in FILES})

    def test_incomplete_is_never_fresh(self):
        self.assertEqual(bindings(self.data, False), tuple(FILES))
        del self.data["trial"]["beforePartHash"]
        for historical in (True, False):
            with self.assertRaises(ValueError):
                bindings(self.data, historical)
        self.data["trial"] = {}
        self.assertEqual(bindings(self.data, True), LEGACY)
        with self.assertRaises(ValueError):
            bindings(self.data, False)

    def test_duplicate_or_residual(self):
        for k, v in (("monitorPids", [1]), ("probeCleanup", False), ("monitorCorePercent", 50)):
            with self.assertRaises(ValueError):
                bindings(dict(self.data, **{k:v}), False)
        t = self.data["trial"]
        t["afterPartHash"] = t["beforePartHash"]
        with self.assertRaises(ValueError):
            bindings(self.data, False)

    @patch("bore_archive.subprocess.check_output")
    def test_pdf_binding(self, info):
        with TemporaryDirectory() as tmp:
            p = Path(tmp)/"bores.pdf"
            p.write_bytes(b"beforePdfHash")
            good = "Pages: 1\nCreator: SOLIDWORKS 2021 SP5.1 (2021301)\nCreationDate: 2026-12-28T09:23:00+08:00"
            for bad in (good.replace("09:23","09:19"),good.replace("SOLIDWORKS","Cairo")):
                info.return_value = bad
                with self.assertRaises(ValueError):
                    check_file(p,"beforePdfHash",self.data,False)
            info.return_value = good
            check_file(p,"beforePdfHash",self.data,False)
            p.write_bytes(b"substitution")
            with self.assertRaises(ValueError):
                check_file(p,"beforePdfHash",self.data,False)
