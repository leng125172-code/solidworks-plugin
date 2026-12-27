import json
from pathlib import Path
import unittest

from check_title_restart import verify, compare_views, verify_installed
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

    def test_printed_change(self):
        folder=self.root/'title-restart'/self.read('titlesave')['profileId']
        original=folder/'original.pdf'
        compare_views(original,folder/'updated.pdf')
        with self.assertRaisesRegex(ValueError,'unchanged title cell'):
            compare_views(original,original)
        with self.assertRaisesRegex(ValueError,'outside title block'):
            compare_views(original,self.root/'holes.pdf')

    def test_installed_lineage(self):
        # Synthetic command metadata for exercising rejection paths.
        def installed(name):
            r=self.read(name)
            r.update(mode='eng'+name,engineerHash='A'*64,commandIds='11,12,13',
                     installModule=True,preloaded=False)
            r['trial'].update(commandIds=r['commandIds'],titleProfile='opened-cancelled',
                              titleCleanup='archived',titleMenu='reviewed')
            return r
        a,b=installed('titlesave'),installed('titleload')
        verify_installed(a,b,'A'*64)
        for key,value in [('engineerHash','B'*64),('profileHash','F'*64),
                          ('probeHash','D'*64),('process',a['process']),('runId',a['runId'])]:
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify_installed(a,{**b,key:value},'A'*64)
        for key in ('titleMenu','titleProfile','titleCleanup','titleRestart','fixtureId'):
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify_installed(a,{**b,'trial':{**b['trial'],key:'bad'}},'A'*64)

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
