import unittest
from v1_matrix import DOC, check, load, render


class MatrixTests(unittest.TestCase):
    def test_published(self):
        rows=load()
        self.assertEqual((DOC/'V1Matrix.md').read_text(),render(rows))
        self.assertEqual(len(rows),119)
        self.assertEqual(len(rows[0]),26)

    def test_no_silent_scope_or_evidence_change(self):
        rows=load()
        for bad in (rows[1:],rows+[rows[0]], [dict(rows[0],类型='替换')]+rows[1:],
                    [dict(rows[0],状态='已通过')]+rows[1:],
                    [dict(rows[0],SLDDRW='失败')]+rows[1:],
                    [dict(rows[0],证据版本='—')]+rows[1:],
                    [dict(rows[0],实印='已通过')]+rows[1:]):
            with self.assertRaises(ValueError):
                check(bad)
