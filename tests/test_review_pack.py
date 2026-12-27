import json
from pathlib import Path
import shutil
import subprocess
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from review_pack import build, CASES, OPERATIONS, PANELS, add_panels, digest, STEP_LABELS, STEP_CHECKS

CHROME=shutil.which('google-chrome') or shutil.which('chromium')


class Worksheet(unittest.TestCase):
    def test_audit_failure_does_not_write(self):
        with TemporaryDirectory() as tmp, patch('review_pack.audit',side_effect=ValueError):
            target=Path(tmp)/'result.html'
            with self.assertRaises(ValueError):
                build(None,None,target)
            self.assertFalse(target.exists())

    def test_panel_import(self):
        evidence=Path(__file__).resolve().parents[1]/'reports'
        with TemporaryDirectory() as tmp:
            root=Path(tmp)
            work=root/'work'
            work.mkdir()
            rows={}
            for mode,*_ in PANELS:
                base=mode.removeprefix('eng')
                row=json.loads((evidence/(base+'.log')).read_text(encoding='utf-8-sig'))
                source=evidence/base/row['trial']['fixtureId']
                (root/mode).mkdir()
                for r in (4,5):
                    name=f'window-R{r}.pdf'
                    shutil.copyfile(source/name,root/mode/name)
                rows[mode]=(row,{p.name:digest(p) for p in (root/mode).glob('*.pdf')})
            data=dict(runs=[],cases=[])
            with patch('review_pack.audit_panel',side_effect=lambda mode,*_:rows[mode]):
                add_panels(data,root,root,work)
                self.assertEqual(len(data['runs']),2)
                self.assertEqual([len(v['pages']) for c in data['cases'] for v in c['variants']],[4]*4)
                self.assertEqual(len({v['name'] for c in data['cases'] for v in c['variants']}),4)
                with self.assertRaisesRegex(ValueError,'repeated panel'):
                    add_panels(data,root,root,work)
                (root/'engpanel'/'window-R4.pdf').write_bytes(b'changed')
                with self.assertRaisesRegex(ValueError,'source changed'):
                    add_panels(dict(runs=[],cases=[]),root,root,work)

    @unittest.skipUnless(CHROME,'headless Chrome unavailable')
    def test_offline_ui(self):
        for include_panels,include_step in [(False,False),(True,False),(True,True)]:
            with self.subTest(panels=include_panels):
                self.exercise_ui(include_panels,include_step)

    def exercise_ui(self,include_panels,include_step):
        template=Path(__file__).with_name('review.html').read_text()
        example=dict(archive='test',runs=['demo'],operations=OPERATIONS,cases=[])
        for mode,title,entry,checks in CASES:
            variants=[dict(name='sample.pdf',pdf='',pages=['']*n)
                      for n in ([4,4] if mode in ('engslots','engclose') else [7])]
            example['cases'].append(dict(id=mode,title=title,entry=entry,checks=checks,variants=variants))
        for mode,title,entry,checks in (PANELS if include_panels else []):
            variants=[dict(name=f'{mode}-R{r}.pdf',label=f'圆角 R{r}',pdf='',pages=['']*4) for r in (4,5)]
            example['cases'].append(dict(id=mode,title=title,entry=entry,checks=checks,variants=variants))
        if include_step:
            variants=[dict(name=f'plate-{n}.pdf',label=f'板厚 {n} mm',thickness=n,pdf='',pages=['']*7) for n in (8,12)]
            example['cases'].append(dict(id='engstepped',title='七孔板改厚',entry='A3',checks=STEP_CHECKS,
                                         variants=variants,labels=STEP_LABELS))
        script="""
        function test(b){if(!b)throw Error('failed')}
        const total=data.cases.length===7?34:data.cases.length===6?28:20;
        test($('progress').textContent.includes('待核 '+total));
        test(page===0 && $('views').children.length===7);
        $('tabs').children[1].click();
        $('views').children[2].click();
        $('zoom').click();
        $('versions').children[1].click();
        test(page===2 && variant===1 && $('screen').classList.contains('zoom'));
        const select=$('row0');
        select.value='有问题'; select.onchange();
        const text=document.querySelector('textarea');
        text.value='<i>问题</i>'; text.oninput();
        const saved=JSON.parse(JSON.stringify(record()));
        $('tabs').children[4].click();
        if(total>=28){
            test($('items').children.length===4);
            test($('versions').children[1].textContent==='圆角 R5');
            $('views').children[3].click();
            $('versions').children[1].click();
            test(page===3 && $('pdf').download==='engpanel-R5.pdf');
            $('tabs').children[5].click();
            test($('pdf').download==='engpartpanel-R4.pdf');
            $('tabs').children[6].click();
        }
        if(total===34){
            test($('entry').textContent.endsWith('× 8 mm'));
            $('views').children[6].click();
            $('zoom').click();
            $('versions').children[1].click();
            test(page===6 && $('screen').classList.contains('zoom'));
            test($('entry').textContent.endsWith('× 12 mm') && $('pdf').download==='plate-12.pdf');
            test($('image').alt.includes('反面沉孔') && $('views').children[5].textContent==='下排孔注');
            $('tabs').children[7].click();
        }
        test($('items').children.length===8);
        dirty=false;
        for(const bad of [{archive:'other'},{runs:[]},{items:[]}]){
            let rejected=false;
            try{restore({...saved,...bad})}catch{rejected=true}
            test(rejected && state[1][0].status==='有问题')
        }
        restore(saved);
        $('tabs').children[1].click();
        test($('row0').value==='有问题' && document.querySelector('textarea').value==='<i>问题</i>');
        test($('progress').textContent.includes('待核 '+(total-1)) && $('summary').textContent.includes('问题 1'));
        document.body.dataset.test='passed';
        """
        html=template.replace('/*DATA*/',json.dumps(example)).replace('</script>',script+'</script>')
        with TemporaryDirectory() as tmp:
            path=Path(tmp)/'index.html'
            path.write_text(html)
            result=subprocess.run([CHROME,'--headless','--disable-background-networking','--disable-sync',
                '--no-first-run','--user-data-dir='+str(Path(tmp)/'profile'),'--dump-dom',path.as_uri()],
                check=True,capture_output=True,text=True,timeout=30)
            self.assertIn('<body data-test="passed">',result.stdout[:6000])
