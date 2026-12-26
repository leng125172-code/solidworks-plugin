import json
from pathlib import Path
import unittest

from check_title_restart import verify
from check_mixed import words, check_gb_frame


class TitleRestart(unittest.TestCase):
    root=Path(__file__).resolve().parents[1]/'reports'

    def read(self,mode):
        return json.loads((self.root/(mode+'.log')).read_text(encoding='utf-8-sig'))

    def test_linkage(self):
        first,second=self.read('titlesave'),self.read('titleload')
        fixture=verify(first,second)
        for key in ('fixtureId','titleRestart','sheetCount','titleFiles','loadWarning'):
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify(first,{**second,'trial':{**second['trial'],key:'wrong'}})
        with self.assertRaises(ValueError):
            verify({**first,'trial':{**first['trial'],'persisted':'unknown'}},second)
        root=self.root/'title-restart'/fixture
        for name in ('original','updated'):
            items=words(root/(name+'.pdf'))
            check_gb_frame(items,mapped=True,updated=name=='updated')
            with self.assertRaises(ValueError):
                check_gb_frame(items,mapped=True,updated=name!='updated')

    def test_overflow_dialogs(self):
        report=self.read('titleblock')
        self.assertEqual(report['mode'],'titleblock')
        self.assertEqual(report['status'],'passed')
        self.assertEqual(report['phase'],'done')
        self.assertEqual(report['trial']['nameDialog'],'T01')
        self.assertEqual(report['trial']['codeDialog'],'T01')
        self.assertEqual(report['trial']['overflowFiles'],'no drawing or pdf')
        self.assertEqual(report['trial']['beforeDatum'],'unchanged')
        self.assertEqual(report['beforeClose'],0)
        self.assertEqual(report['remainingPids'],[])
        self.assertEqual(report['eventCheck'],'clear')
        self.assertIs(report['probeCleanup'],True)
