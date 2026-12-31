"""Keep the P0 supplement complete without granting any native V1 credit."""
from pathlib import Path
import re
import unittest

ROOT=Path(__file__).resolve().parents[1]
DOC=ROOT/'docs'/'PlateBenchmarks.md'


class PlateCoverage(unittest.TestCase):
    def test_contract(self):
        parts=[f'BM-{i:02d}' for i in range(1,5)]
        cases=[f'TC-{group}-{i:02d}' for group,n in
               [('TAP',5),('HOLE',4),('SLOT',3),('ERR',3)] for i in range(1,n+1)]
        rows=[line.split('|')[1:-1] for line in DOC.read_text().splitlines()
              if line.startswith(('|BM-', '|TC-'))]
        self.assertCountEqual([r[0] for r in rows],parts+cases)
        for row in rows:
            self.assertEqual(len(row),4 if row[0] in parts else 3)
            self.assertTrue(all(cell.strip() for cell in row))
        self.assertIn('(PlateBenchmarks.md)',(ROOT/'docs'/'V1Scope.md').read_text())
        # The local specification is deliberately outside the public repository.
        # When available it must agree with the tracked scope in both directions.
        source=ROOT/'TEST_SPEC_PLATE_DRAWING.md'
        if source.exists():
            text=source.read_text()
            self.assertCountEqual(re.findall(r'^\| \*\*(BM-\d+)\*\*',text,re.M),parts)
            self.assertCountEqual(re.findall(r'^\* \*\*(TC-[A-Z]+-\d+)',text,re.M),cases)
