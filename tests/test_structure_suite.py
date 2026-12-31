import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from structure_suite import select, run, GROUPS


class SuiteTests(unittest.TestCase):
    def test_documented_entry_points(self):
        doc=(Path(__file__).resolve().parents[1]/'docs'/'StructureTests.md').read_text()
        modes={mode for _,mode in select(list(GROUPS))}
        parts=set('frompart largepart precision a4auto a4part partslots partwindow partpanel'.split())
        guard={'slotguard'}
        for label,expected in [('SLDPRT 新建',parts),('SLDDRW 补标',modes-parts-guard),
                               ('未保存拦截',guard)]:
            prefix=f'- {label}（{len(expected)} 项） '
            rows=[line[len(prefix):] for line in doc.splitlines() if line.startswith(prefix)]
            self.assertEqual(len(rows),1)
            self.assertCountEqual(rows[0].split('、'),expected)

    def test_plan(self):
        cases=select(list(GROUPS))
        self.assertEqual(len(cases),20)
        self.assertEqual(len({mode for group,mode in cases}),len(cases))
        for names in [[],['bogus'],['holes','holes']]:
            with self.assertRaises(ValueError):
                select(names)

    @patch('structure_suite.host_alias',return_value='win10')
    def test_archive_and_stop(self,_):
        for fault in ('none','stale','different','failed'):
            with self.subTest(fault=fault),tempfile.TemporaryDirectory() as tmp:
                root=Path(tmp)
                reports=root/'reports'
                reports.mkdir()
                (reports/'slots.pdf').write_bytes(b'%PDF-old')
                calls=[]
                def fake(mode,folder):
                    calls.append(mode)
                    uid=str(len(calls))*32
                    raw=reports/'runs'/f'{mode}-{uid}'
                    raw.mkdir(parents=True)
                    (folder/'controller.log').write_text(f'Trial evidence: reports/runs/{mode}-{uid}\n')
                    result=json.dumps(dict(mode=mode,runId=uid,status='failed' if fault=='failed' else 'passed',
                        phase='done',probeHash=('a' if fault!='different' else str(len(calls)))*64))
                    (raw/'output.log').write_text(result)
                    (reports/f'{mode}.log').write_text(result)
                    for pdf in GROUPS['slots'][2][mode][1]:
                        if fault!='stale':
                            (reports/'new').write_bytes(b'%PDF-new')
                            (reports/'new').replace(reports/pdf)
                if fault=='none':
                    batch=run(['slots'],root,fake)
                    self.assertTrue(all(p.read_bytes()==b'%PDF-new' for p in batch.rglob('*.pdf')))
                    self.assertEqual(len(list(batch.rglob('*.pdf'))),15)
                    self.assertEqual(len(list(batch.rglob('result.json'))),9)
                else:
                    with self.assertRaises(ValueError):
                        run(['slots'],root,fake)
                    self.assertEqual(len(calls),2 if fault=='different' else 1)
                    index=next(reports.glob('structures-*/index.md')).read_text()
                    self.assertIn('未通过，已停止',index)

    @patch('structure_suite.host_alias',return_value='other')
    def test_host(self,_):
        with self.assertRaises(ValueError):
            run(['holes'])
