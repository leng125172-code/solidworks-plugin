from hashlib import sha256
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import cairo
import compare_h13 as h13


class TestH13Comparison(unittest.TestCase):
    def setUp(self):
        directory=TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.run=Path(directory.name)
        self.pdf=self.run/h13.PDF
        self.trial=dict(fixtureId="b"*32,h13SheetMm="420x297",h13ReviewButton="blocked",
                        h13X="0,15,45,75,105,120",h13Y="0,15,45,75,90",h13ReviewSha256="a"*64)
        plain=";".join(f"RD{n}:4:False:4" for n in range(2,8))
        self.trial.update(h13SectionA="RD1:1.44634237:True:1.45;"+plain+";RD8:3.59655752:True:3.60",
                          h13SectionB="RD1:3.5:True:3.50;"+plain+";RD8:10:False:10",
                          h13SectionC="RD1:5.59655752:True:5.60")
        self.generate()

    def test_reference_flags_values_and_precision(self):
        h13.check_references(self.trial)
        for old,new in (("1.45","1.44"),("True","False"),("3.60","3.6"),("RD1","RD2"),
                        ("1.44634237","1.449"),("1.44634237","nan")):
            bad=dict(self.trial,h13SectionA=self.trial["h13SectionA"].replace(old,new))
            with self.assertRaises(ValueError):
                h13.check_references(bad)

    def generate(self,width=420,pages=1):
        doc=cairo.PDFSurface(str(self.pdf),width*72/25.4,297*72/25.4)
        ctx=cairo.Context(doc)
        for i in range(pages):
            ctx.move_to(15,20)
            ctx.show_text("mock")
            ctx.show_page()
        doc.finish()
        self.trial["h13PreviewSha256"]=sha256(self.pdf.read_bytes()).hexdigest()

    def test_paper_and_count(self):
        h13.check_file(self.pdf,self.trial)
        for width,pages in [(210,1),(420,2)]:
            self.generate(width,pages)
            with self.assertRaisesRegex(ValueError,"one A3"):
                h13.check_file(self.pdf,self.trial)

    @patch("compare_h13.subprocess.run")
    @patch("compare_h13.preview")
    def test_no_cross_run_or_path(self,preview,remote):
        def bind():
            data=json.dumps(dict(trial=self.trial)).encode()
            (self.run/"output.log").write_bytes(data)
            preview.return_value=dict(log=sha256(data).hexdigest())
            return h13.bind(None,self.run,"a"*64,True)
        self.trial["fixtureId"]="../secret"
        with self.assertRaises(ValueError):
            bind()
        self.trial["fixtureId"]="b"*32
        self.trial["h13PreviewSha256"]="d"*64
        with self.assertRaisesRegex(ValueError,"digest mismatch"):
            bind()
        remote.assert_not_called()

    def test_coverage_is_per_site(self):
        self.trial["h13CalloutRims"]="15,45,7/15,45,13/15,75,8/15,15,8"
        missing=h13.coverage(self.trial)
        self.assertEqual(len(missing),9)
        self.assertNotIn("H05",missing)
        for rim in ("15,45,13","15,75,9","15,46,13"):
            with self.assertRaises(ValueError):
                h13.coverage(dict(self.trial,h13CalloutRims=self.trial["h13CalloutRims"]+"/"+rim))

    def test_vector_leader_traversing_other_hole(self):
        case=dict(self.trial,h13ViewBoxesMm="69.1,161,189.1,251",h13CalloutRims="45,45,14")
        outline=[((189.02,46.05),(189.02,136.01)),((69,136.01),(189.02,136.01))]
        # H06 and H01 in the actual run 40 PDF. The line passes through H01.
        hit=[((108.83,86.33),(46.09,29.9)),((16,29.9),(46.09,29.9))]
        self.assertEqual(h13.leader_issues(case,outline+hit),["H06 引线穿过或紧贴 H01 孔口"])
        clean=[((107.38,89.04),(42,70)),((42,70),(12,70))]
        self.assertFalse(h13.leader_issues(case,outline+clean))
        self.assertTrue(h13.leader_issues(case,clean[:1]))
        self.assertTrue(h13.leader_issues(case,clean+clean))

    def test_review_evidence(self):
        trace=self.run/h13.TRACE
        trace.write_text("approved=False count=39 issues=2 marks=17 warnings=1\none\ntwo\n")
        self.trial.update(h13ReviewSha256=sha256(trace.read_bytes()).hexdigest(),h13Dimensions="21/1/0/8/8/1/0")
        h13.check_review(trace,self.trial)
        for change in [dict(h13Dimensions="21/1/0/8/8/0/0"),dict(h13ReviewButton="available"),
                       dict(h13ReviewSha256="c"*64)]:
            with self.assertRaises(ValueError):
                h13.check_review(trace,dict(self.trial,**change))
        trace.write_text("approved=False count=39 issues=2 marks=17 warnings=1\none\n")
        self.trial.update(h13ReviewSha256=sha256(trace.read_bytes()).hexdigest())
        with self.assertRaises(ValueError):
            h13.check_review(trace,self.trial)

    def split_sheet(self):
        self.trial.update(h13Views="3",h13Dimensions="24/1/0",h13Auxiliary="rear+ABC-discarded")
        trace=self.run/h13.TRACE
        trace.write_text("approved=False count=25 issues=1 marks=0 warnings=0\nH31\n")
        self.trial["h13ReviewSha256"]=sha256(trace.read_bytes()).hexdigest()
        sections=self.run/h13.SECTION_LOG
        original=dict(self.trial)
        for key,values in (
            ("A",["14:<MOD-DIAM>|14","4:4","1570.7963267949:90°","8:<MOD-DIAM>|8","14:14","2059.48851735:118°"]),
            ("B",["15:<MOD-DIAM>|15","4:4","10:<MOD-DIAM>|10","10:10","6:<MOD-DIAM>|6 贯穿","8:<MOD-DIAM>|8"]),
        ):
            col="h13Section"+key
            rows=original[col].split(";")
            rows[1:7]=[f"RD{i}:"+v.replace(":",":False:") for i,v in enumerate(values,2)]
            if key=="B":
                rows[-1]="RD8:10:False:<MOD-DIAM>|10"
            original[col]=";".join(rows)
            self.trial[col]=original[col].encode("ascii","replace").decode()
        raw="\n".join(k+"="+original["h13Section"+k] for k in "CAB")
        sections.write_text(raw)
        self.trial["h13AxesSha256"]=sha256(sections.read_bytes()).hexdigest()
        return trace,sections,raw

    def test_split_sheet_and_section_log(self):
        trace,sections,raw=self.split_sheet()
        h13.check_review(trace,self.trial)
        with self.assertRaises(ValueError):
            h13.check_review(trace,dict(self.trial,h13Dimensions="24/1/0/0/8/8/1"))
        h13.check_section_log(sections,self.trial)
        with self.assertRaises(ValueError):
            h13.check_section_log(sections,dict(self.trial,h13SectionB="wrong"))
        for old,new in (("贯穿","贯窗"),("90°","90?"),("118°","118度")):
            sections.write_text(raw.replace(old,new))
            with self.assertRaisesRegex(ValueError,"section display"):
                h13.check_section_log(sections,dict(self.trial,h13AxesSha256=sha256(sections.read_bytes()).hexdigest()))
        sections.write_text("")
        with self.assertRaises(ValueError):
            h13.check_section_log(sections,self.trial)

    @patch("compare_h13.preview")
    def test_bind_reopened_section_log(self,preview):
        _,sections,raw=self.split_sheet()
        def bind(fetch=False):
            report=json.dumps(dict(trial=self.trial)).encode()
            (self.run/"output.log").write_bytes(report)
            preview.return_value=dict(log=sha256(report).hexdigest())
            return h13.bind(None,self.run,"a"*64,fetch)
        bind()  # Prior three-view probes had no auxiliary reopen.
        original=raw.replace("RD1:","尺寸1:")
        for letter in "ABC":
            key="h13Section"+letter
            self.trial[key]=self.trial[key].replace("RD1:","??1:")
        sections.write_text(original)
        reopened=self.run/h13.REOPENED_LOG
        data="\r\n".join(sorted(original.splitlines())).encode()
        self.trial.update(h13AuxiliaryReopen="rear+ABC-17",h13AxesSha256=sha256(sections.read_bytes()).hexdigest(),
                          h13ReopenedSha256=sha256(data).hexdigest())
        with self.assertRaisesRegex(ValueError,"missing section"):
            bind()
        with patch("compare_h13.check_file"), patch("compare_h13.subprocess.run") as remote:
            reopened.symlink_to(self.run/"missing")
            with self.assertRaisesRegex(ValueError,"linked evidence"):
                bind(True)
            remote.assert_not_called()
            reopened.unlink()
            def copy(args,check):
                self.assertTrue(check)
                self.assertEqual(args[-2],"win10:AppData/Local/SWOffline/fixtures/"+"b"*32+"/H13-reopened-only.txt")
                args[-1].write_bytes(data)
            remote.side_effect=copy
            self.trial["h13ReopenedSha256"]="a"*64
            with self.assertRaisesRegex(ValueError,"digest mismatch"):
                bind(True)
            self.assertFalse(reopened.exists())
            self.trial["h13ReopenedSha256"]=sha256(data).hexdigest()
            bind(True)
            self.assertEqual(reopened.read_bytes(),data)
        bind()
        # Identical ASCII evidence and valid measurements can hide a renamed dimension.
        reopened.write_text(original.replace("尺寸1:","大小1:"))
        with self.assertRaisesRegex(ValueError,"digest mismatch"):
            bind()
        self.trial["h13ReopenedSha256"]=sha256(reopened.read_bytes()).hexdigest()
        with self.assertRaisesRegex(ValueError,"reopened section records changed"):
            bind()

    def test_run36_cannot_pass_on_binding_or_raw_count(self):
        trial=dict(self.trial,h13HiddenViews="visible/visible/visible",h13Views="7",h13Dimensions="21/1/0/0/8/8/1",
            h13CalloutRims="105,75,13/15,15,8/15,45,13/15,45,7/15,75,8/45,15,8.5/45,45,14/45,75,10/75,15,8.5/75,75,8")
        self.assertEqual(h13.coverage(trial),["H07","H08","H12"])
        self.assertEqual(len(h13.blockers(trial)),4)
        trial["h13CalloutRims"]+="/75,45,15/105,45,10/105,15,14"
        trial["h13ReviewButton"]="available"
        self.assertEqual(len(h13.blockers(trial)),2)
        trial["h13CalloutRims"]=trial["h13CalloutRims"].replace("/15,45,7/","/")
        self.assertIn("背视及轴剖另验",h13.blockers(trial)[0])
        trial["h13Views"]="3"
        self.assertTrue(h13.blockers(trial))
        trial["h13Dimensions"]="23/1/0"
        self.assertFalse(h13.blockers(trial))
        trial["h13HiddenViews"]="visible/visible/removed"
        self.assertTrue(h13.blockers(trial))

    def test_swapped_pdf(self):
        self.pdf.write_bytes(self.pdf.read_bytes()+b"\n")
        with self.assertRaises(ValueError):
            h13.check_file(self.pdf,self.trial)


if __name__=="__main__":
    unittest.main()
