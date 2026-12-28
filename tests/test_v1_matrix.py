from hashlib import sha256
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from v1_matrix import DOC, NATIVE, HUMAN, CLOUD, UNKNOWN, check, load, render


class MatrixTests(unittest.TestCase):
    def test_published(self):
        rows=load()
        self.assertEqual((DOC/'V1Matrix.md').read_text(),render(rows))
        self.assertEqual(len(rows),125)
        self.assertEqual(len(rows[0]),45)

    def test_no_silent_scope_or_evidence_change(self):
        rows=load()
        for bad in (rows[1:],rows+[rows[0]], [dict(rows[0],类型='替换')]+rows[1:],
                    [dict(rows[0],状态='已通过')]+rows[1:],
                    [dict(rows[0],SLDDRW='失败')]+rows[1:],
                    [dict(rows[0],证据版本='—')]+rows[1:],
                    [dict(rows[0],实印='已通过')]+rows[1:]):
            with self.assertRaises(ValueError):
                check(bad)

    def test_frozen_and_probe_hashes_are_distinct(self):
        rows=load()
        candidate=next(r for r in rows if r['证据版本']=='C/engslots')
        probe=next(r for r in rows if r['证据版本'].startswith('探针/'))
        for row,changes in [(candidate,dict(DLL_SHA256=probe['探针SHA256'])),
                            (probe,dict(安装包SHA256=candidate['安装包SHA256'])),
                            (candidate,dict(构建commit='58ce4ca')),
                            (candidate,dict(安装包SHA256=UNKNOWN))]:
            with self.subTest(changes=changes),self.assertRaises(ValueError):
                check([dict(r,**changes) if r is row else r for r in rows])

    def test_promotions_require_per_gate_bound_evidence(self):
        rows=load()
        row=rows[0]
        # Generated test data lives only in a temporary directory.
        def fake(key):
            return sha256(key.encode()).hexdigest()
        row.update(构建commit=fake('source')[:40],安装包SHA256=fake('package'),
                   DLL_SHA256=fake('module'),证据版本='安装版/test',测试证据='fixture')
        with tempfile.TemporaryDirectory() as tmp,patch('v1_matrix.DOC',Path(tmp)):
            path=Path(tmp)/'V1Evidence'/'H01.json'
            path.parent.mkdir()
            record={k:row[k] for k in ('ID','样件编号','构建commit','安装包SHA256','DLL_SHA256','证据版本','测试证据')}
            proofs={}
            record.update(SOLIDWORKS='2021 SP5.1',逐项证据=proofs)

            def bind():
                path.write_text(json.dumps(record))
                row['验收记录SHA256']=sha256(path.read_bytes()).hexdigest()

            def promote(keys,status):
                for k in keys:
                    row[k]='已通过'
                    proofs[k]=dict(结论=row[k],运行编号=k.removesuffix('关联') or k,
                                   预期='A',实测='A',证据SHA256=fake(k))
                row['状态']=status
                bind()
                self.assertEqual(check(rows)[status],1)

            promote(NATIVE,'原生通过')
            row['视觉']='验收中'
            row['状态']='待人工验收'
            check(rows)
            promote(HUMAN,'待研发云验收')
            promote(CLOUD,'已通过')
            for key,bad in [('DLL_SHA256',fake('other')),('构建commit',UNKNOWN),('样件编号','other')]:
                old=record[key]
                record[key]=bad
                bind()
                with self.assertRaises(ValueError):
                    check(rows)
                record[key]=old
            proofs['SLDDRW']['运行编号']='SLDPRT'
            proofs['SLDDRW关联']['运行编号']='SLDPRT'
            bind()
            with self.assertRaises(ValueError):
                check(rows)
            proofs.pop('SLDDRW关联')
            bind()
            with self.assertRaises(ValueError):
                check(rows)
            path.write_text('{}')
            with self.assertRaises(ValueError):
                check(rows)
