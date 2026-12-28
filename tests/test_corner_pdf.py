"""Exercise the PDF comparison CLI with the two published sheets and damaged copies."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from check_corner_pdf import NAMES, pdf

HERE = Path(__file__).resolve().parent


class Corners(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.folder = Path(tmp.name)
        with pdf.open(HERE.parent / "docs/CornerProof.pdf") as book:
            for i, stem in enumerate(["master", "actual"]):
                with pdf.open() as out:
                    out.insert_pdf(book, from_page=i, to_page=i)
                    out.save(self.folder / (stem+".pdf"))
        areas = [(115,247,85,40), (10,66,155,36), (10,273,85,14), (10,10,190,56)]
        self.profile = dict(name="校样", fourCorners=True, widthMm=210, heightMm=297,
                            reserved=[dict(name=n, x=x, y=y, width=w, height=h)
                                      for n,(x,y,w,h) in zip(NAMES, areas)],
                            fields=[dict(property="图号",numberPosition="左上"), dict(property="图号",numberPosition="底部",
                                    cell=dict(x=139,y=24,width=61,height=15))])

    def check(self, error="", code="SAMPLE-0002", values=None):
        options = []
        if values is not None:
            (self.folder/"values.json").write_text(json.dumps(values))
            options = ["--values", "values.json"]
        (self.folder/"p.json").write_text(json.dumps(dict(profiles=[self.profile])))
        result = subprocess.run([sys.executable, str(HERE/"check_corner_pdf.py"), "master.pdf",
                                 "actual.pdf", code, "--profiles", "p.json", "--name", self.profile["name"], *options],
                                cwd=self.folder, text=True, capture_output=True)
        self.assertEqual(result.returncode, int(bool(error)), result.stderr)
        if error:
            self.assertIn(error, result.stderr)

    def damage(self, change):
        with pdf.open(self.folder/"actual.pdf") as doc:
            change(doc[0])
            doc.saveIncr()

    def test_pair(self):
        self.check()
        self.check("两处图号", "SAMPLE-0001")

    def test_title_values(self):
        self.profile = json.loads((HERE.parent/"docs/CornerA4.json").read_text())["profiles"][0]
        expected = {"图名":"定位板 B", "ERP":"DEMO-8"}
        self.check(values=expected)
        self.check("位置错误 图名",values=dict(expected,图名="定位板 A"))
        self.check("位置错误 ERP",values=dict(expected,ERP="DEMO-6"))
        self.check("全部非图号",values={"图名":"定位板 B"})
        self.profile["fields"][-1]["cell"]["x"] = 10
        self.check("位置错误 ERP",values=expected)

    def test_old_number_left_behind(self):
        self.damage(lambda page: page.insert_text((400, 740), "SAMPLE-0001", fontsize=6))
        self.check("图号单元格存在其他文字")

    def test_overlapping_cells(self):
        self.profile["fields"].append(dict(target="图名", property="名称",
                                           cell=dict(x=140,y=30,width=15,height=4)))
        self.check("标题栏文字区重叠")

    def test_upper(self):
        self.damage(lambda p: p.draw_line((360,80), (380,90)))
        self.check(NAMES[0])

    def test_lower(self):
        self.damage(lambda p: p.draw_line((50,600), (80,600)))
        self.check(NAMES[1])

    def test_angle(self):
        def upright(page):
            page.add_redact_annot(page.search_for("SAMPLE-0002")[0])
            page.apply_redactions()
            page.insert_text((110,52), "SAMPLE-0002")
        self.damage(upright)
        self.check("角度不符")

    def test_cell(self):
        self.profile["fields"][1]["cell"]["width"] = 15
        self.check("位置或角度")

    def test_source(self):
        self.profile["fields"][1]["property"] = "旧图号"
        self.check("同一属性")

    def test_paper(self):
        self.profile["heightMm"] = 310
        self.check("纸幅")


if __name__ == "__main__":
    unittest.main()
