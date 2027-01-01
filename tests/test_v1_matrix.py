from hashlib import sha256
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from v1_matrix import DOC, NATIVE, HUMAN, CLOUD, UNKNOWN, check, check_origin, load, render


class MatrixTests(unittest.TestCase):
    def test_published(self):
        rows=load()
        self.assertEqual((DOC/'V1Matrix.md').read_text(),render(rows))
        self.assertEqual(len(rows),129)
        plate=next(r for r in rows if r['ID']=='H13')
        self.assertEqual(plate['视图要求'],'主侧轴＋坐标引线')
        self.assertEqual(len(rows[0]),45)

    def test_finish_modes_are_bound_to_the_right_benchmark(self):
        from contextlib import redirect_stdout
        from io import StringIO
        from check_finish import FINISH_MODES as installed
        from v1_atlas import cases
        from v1_matrix import FINISH_MODES
        self.assertEqual(set(installed),set(FINISH_MODES))
        out=StringIO()
        with redirect_stdout(out):
            cases(installed)
        self.assertEqual([line.split()[3] for line in out.getvalue().splitlines()],
                         [FINISH_MODES[m] for m in installed])
        for mode,code in FINISH_MODES.items():
            other='P01' if code!='P01' else 'P02'
            with self.subTest(mode=mode),self.assertRaisesRegex(ValueError,'finish mode'):
                check([dict(r,测试证据=mode.upper()) if r['ID']==other else r for r in load()])

    def test_chamfer_receipts_cannot_be_promoted_or_moved(self):
        row=next(r for r in load() if r['ID']=='P01')
        self.assertIn('R191',row['证据版本'])
        for pair in row['测试证据'].split():
            mode,run=pair.split('@')
            with self.assertRaisesRegex(ValueError,'isolated finish'):
                check_origin({'mode':mode},('P02','SLDPRT'))
            with self.assertRaisesRegex(ValueError,'diagnostic or reference|isolated slot'):
                check_origin({'运行编号':run.upper()},('P01','SLDPRT'))
            with self.assertRaisesRegex(ValueError,'slot short run reused'):
                check([dict(r,证据版本='REF-P',测试证据=run) if r['ID']=='P02' else r for r in load()])
        with self.assertRaisesRegex(ValueError,'changed slot short run'):
            check([dict(r,改模重开='部分') if r['ID']=='P01' else r for r in load()])

    def test_boss_save_failure_is_not_a_delivery(self):
        row=next(r for r in load() if r['ID']=='P08')
        self.assertIn('R203',row['证据版本'])
        self.assertEqual((row['状态'],row['SLDPRT'],row['SLDDRW']),('失败','失败','部分'))
        for pair in row['测试证据'].split():
            mode,run=pair.split('@')
            with self.assertRaisesRegex(ValueError,'diagnostic or reference|isolated slot'):
                check_origin({'运行编号':run},('P08','SLDPRT'))
        with self.assertRaisesRegex(ValueError,'changed slot short run'):
            check([dict(r,SLDPRT='部分',状态='部分通过') if r['ID']=='P08' else r for r in load()])

    def test_channel_retries_preserve_diagnostics_and_short_runs(self):
        rows=load()
        for code,version,status,drawing,pdf in [
                ('P05', '安装版/R204+R207+R212+R213', '部分通过', '部分', '部分'),
                ('P06', '安装版/R205+R206+R208+R209+R210+R211', '部分通过', '部分', '部分'),
        ]:
            row=next(r for r in rows if r['ID']==code)
            self.assertEqual((row['证据版本'],row['SLDPRT'],row['SLDPRT关联']),(version,'部分','部分'))
            self.assertEqual((row['状态'],row['SLDDRW'],row['PDF']),(status,drawing,pdf))
            pairs=row['测试证据'].split()
            self.assertEqual(len(pairs),len(version.split('+')))
            for pair in pairs:
                with self.assertRaisesRegex(ValueError,'diagnostic or reference|isolated slot'):
                    check_origin({'运行编号':pair.split('@')[1].upper()},(code,'PDF'))
            with self.assertRaisesRegex(ValueError,'changed slot short run'):
                check([dict(r,PDF='已通过') if r['ID']==code else r for r in rows])

        with self.assertRaisesRegex(ValueError,'diagnostic or reference'):
            check_origin({'证据SHA256':'68ab65b4ac8d2980adacd0c262c170116ae2a1a593b1041560a10085c20f60cc'},('P06','几何'))

    def test_drawing_error_survives_successful_retry(self):
        row=next(r for r in load() if r['ID']=='P02')
        self.assertIn('R197',row['证据版本'])
        self.assertEqual((row['状态'],row['SLDDRW']),('失败','失败'))
        for pair in row['测试证据'].split():
            mode,run=pair.split('@')
            with self.assertRaisesRegex(ValueError,'isolated finish'):
                check_origin({'mode':mode},('P01','SLDDRW'))
            with self.assertRaisesRegex(ValueError,'diagnostic or reference|isolated slot'):
                check_origin({'运行编号':run},('P02','SLDDRW'))
        with self.assertRaisesRegex(ValueError,'changed slot short run'):
            check([dict(r,SLDDRW='部分',状态='部分通过') if r['ID']=='P02' else r for r in load()])

    def test_independent_slots_and_pocket_sides(self):
        from contextlib import redirect_stdout
        from io import StringIO
        from v1_atlas import cases
        rows=load()
        by_id={row['ID']:row for row in rows}
        for code,site in [('N20','arcslot'),('N21','notch'),('N22','r3front'),('N23','r3rear')]:
            for suffix in ('part','drawing'):
                mode='eng'+site+suffix
                with redirect_stdout(StringIO()) as out:
                    cases([mode])
                self.assertEqual(out.getvalue().split()[3],code)
                self.assertEqual(len(out.getvalue().splitlines()),1)
        for target,foreign in [('B03','N21'),('N23','N22'),('X14','N22'),('N20','N21')]:
            source=by_id[foreign]['测试证据']
            for evidence in (source,source.split()[0].split('@')[1].upper()):
                with self.subTest(target=target,evidence=evidence),self.assertRaisesRegex(ValueError,'slot'):
                    check([dict(r,测试证据=evidence) if r['ID']==target else r for r in rows])
        for key in ('构建commit','安装包SHA256','DLL_SHA256','探针SHA256','测试证据','改模重开'):
            value='部分' if key=='改模重开' else by_id['N20'][key]
            with self.subTest(key=key),self.assertRaisesRegex(ValueError,'slot'):
                check([dict(r,**{key:value}) if r['ID']=='N21' else r for r in rows])
        for evidence in (dict(mode='engnotchdrawing'),
                         dict(arcslotDrawingSha256='79f59de4acb260016da2c17d73feef61a0f70a2243e7f5588d00ac533d5bec3b'),
                         dict(guestSha256='b76f2cff2f47b97f04231e1a65d6631795afb164de7e19f1a4864b2d02289a79'),
                         dict(PDF_SHA256='5ca838b339c54fc8341705fe50eb2537d28c120773dac8fea60f1f6b683ccf62')):
            with self.assertRaisesRegex(ValueError,'isolated slot'):
                check_origin(evidence,('B03','PDF'))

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

    def test_reference_or_discarded_preview_cannot_be_promoted(self):
        rows=load()
        row=next(r for r in rows if r['ID']=='H13')
        row.update(安装包SHA256=sha256(b'package').hexdigest(),DLL_SHA256=sha256(b'installed').hexdigest(),
                   探针SHA256=UNKNOWN,证据版本='安装版/engholes',测试证据='handoff/H13.pdf',
                   PDF='已通过',视觉='待人工验收',改模重开='待验',状态='部分通过')
        fields=('ID','样件编号','构建commit','安装包SHA256','DLL_SHA256','证据版本','测试证据')
        proof=dict(运行编号='engineer-13',结论='已通过',预期='对照 PrintReference.pdf 第 5 页',
                   实测='H13.pdf 与参考图一致',证据SHA256=sha256(b'final').hexdigest())
        reference=sha256((DOC/'PrintReference.pdf').read_bytes()).hexdigest()
        with tempfile.TemporaryDirectory() as tmp,patch('v1_matrix.DOC',Path(tmp)):
            path=Path(tmp)/'V1Evidence'/'H13.json'
            path.parent.mkdir()

            def verify(source,gate):
                candidate=dict(row,**source)
                data={k:candidate[k] for k in fields}
                data.update(SOLIDWORKS='2021 SP5.1',逐项证据={'PDF':dict(proof,**gate)})
                path.write_text(json.dumps(data))
                candidate['验收记录SHA256']=sha256(path.read_bytes()).hexdigest()
                check([candidate if r is row else r for r in rows])

            verify({}, {})
            for source,gate in [
                (dict(证据版本='安装版/h13part'),{}),
                (dict(测试证据='docs/PrintReference.pdf#page=5'),{}),
                (dict(测试证据=r'local\H13-PREVIEW-only.pdf'),{}),
                ({},dict(mode='h13part')),
                ({},dict(mode='engbm02pdferrordrawing')),
                ({},dict(运行编号='engbm02compounddrawing-a0fc0c0b3f9c43bd9b2249f5cb194a61')),
                ({},dict(runId='1186aae2e5854dc49dfa62fcf220a37f')),
                ({},dict(证据SHA256='391d0b0756c76366b3aa83f98fcd4c06cb27dc77359bb5695542cc725deec777')),
                ({},dict(运行编号='ENGNOTCHPART-DCD4C764088A4F6DA3464CF0E7E24527')),
                ({},dict(runId='c5d60fab976c4dca8c81db927605faa3')),
                ({},dict(runId='6e1f01f4e48d4f1995d297a7f69620f1')),
                ({},dict(runId='c247640781ae419e80ea997373b3bd23')),
                ({},dict(guestSha256='3fede8dea32a894a1b12230851d313f51869ab037a721657aa8b9e056b4738b8')),
                ({},dict(log='28976aed09abb004ed16c9380c8f5e36911b0ca704df6ecffaf549c1fd7c9634')),
                ({},dict(证据SHA256='681dc055eadbccd839567d050e1369d1966d3bc8d7abc150d6af2602c4469e5a')),
                ({},dict(证据SHA256='0cdff9f425a7acf4634456f686e56d80aa15e143c60fadfd4a1edf300ece6f42')),
                ({},dict(证据SHA256='79a66c8c96aee909e0e34aefe4d40647eaf9323f5ef3e67b26166933f69a9a73')),
                ({},dict(证据SHA256='367c5c4ec5945782b6f96a33ab6ad4b1ba392b8c3600ef091e152107df4b29d2')),
                ({},dict(runId='4d671d95db724343a145f3657c2e78fb')),
                ({},dict(guestSha256='eeb8bfb9a9c1d794ae6a3bb18bfae2a7da60515765d7f19ec74c773b60c8637c')),
                ({},dict(notchDrawingSha256='b0845bb0b59a4451682df1e12561ac6bef21467dd0edc933f0bde923fc4636ee')),
                ({},dict(notchPdfSha256='c1669ac17aaa3cc26c50157eae5b8087df7ec7e78159cf403670430dfedd0afa')),
                ({},dict(runId='81e7b786e3d44d82b31810aee6e65113')),
                ({},dict(证据SHA256='46d4078efbff64a570c7dfb7d55dbfad722359a4bb82f223f0d8b06b83f883a2')),
                ({},dict(log='318ee21814dcdc196b752ba5f21a20013495a919cd3d9e4f0c21e345d9052a47')),
                ({},dict(SLDDRW_SHA256='ad4c9cca2a335e2d525f5ef3f34cca6d505e9e8f351f86f74883e0b89e6fc825')),
                ({},dict(PDF_SHA256='512a18bdfd2af27cdf4338cdee832116600268d18f85ef980ae135b375659fc6')),
                ({},dict(notchDrawingSha256='AD4C9CCA2A335E2D525F5EF3F34CCA6D505E9E8F351F86F74883E0B89E6FC825')),
                ({},dict(notchPdfSha256='512A18BDFD2AF27CDF4338CDEE832116600268D18F85EF980AE135B375659FC6')),
                ({},dict(guestSha256='46D4078EFBFF64A570C7DFB7D55DBFAD722359A4BB82F223F0D8B06B83F883A2')),
                ({},dict(runId='ab9ed5c276454b549196fa1a427c3571')),
                ({},dict(runId='f3db0f128e49410a99365e1321a81fe9')),
                ({},dict(runId='edd34d5b600c47f588c2c1344235061d')),
                ({},dict(runId='cb2d6d268df04fe8bcca6c1e8213ee60')),
                ({},dict(runId='ea4c44ff4ada400c88389a6074dfbc98')),
                ({},dict(证据SHA256='a4ad87d4d03651b6319b95eae2911dd6f75e513476125a76d11a701694ad2db5')),
                ({},dict(证据SHA256='df0e0e2e42186dad1732b25e48d50a46eb15caf7957f51d032affc88f696e73c')),
                ({},dict(证据SHA256='0bb18926021960ae349811b27fc4e44290c1283fee47a4e7caa74d9caf500733')),
                ({},dict(证据SHA256='2a28f0bb98001a5be08d22fd97a31198387112c1d086de2a90d8e1d06872be79')),
                ({},dict(PDF_SHA256='6da843b7fabb5145ca62968586712a91181d851ad49dc1166cdeb313c7238026')),
                ({},dict(scope='SLDPRT-preview-discard-only')),
                ({},dict(运行编号='reports/runs/h13part-'+'a'*32)),
                ({},dict(运行编号='E658167AAA2B4FCC82016D2511810C18')),
                ({},dict(运行编号='engh13drawing-a303ad8de7634dbc8ae8072a7a2665d5')),
                ({},dict(运行编号='engh13change-54451effd1704615bd5920298e0748b9')),
                ({},dict(runId='e12ea0a377b94d24aa842cdbd5d52736')),
                ({},dict(证据SHA256='530250304d324ad2903535a04ce981f6e008171aa60f380a3b5802c5946d1c7d')),
                ({},dict(PDF_SHA256='452f0b8e864222c2b67a365b281c0429a4bdb64b056e6537099282835dd4c2b5')),
                ({},dict(证据文件='H13-pilot-only.pdf')),
                ({},dict(证据SHA256=reference)),
                ({},dict(证据SHA256='8b084fd90a9b285641a4b8d8e5a0b69411296972e351fc250a28a4a24757fadb')),
            ]:
                with self.subTest(source=source,gate=gate),self.assertRaisesRegex(ValueError,'diagnostic or reference'):
                    verify(source,gate)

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
