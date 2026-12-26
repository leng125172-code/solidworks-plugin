import json
from pathlib import Path
import shutil
import subprocess
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from review_pack import build, CASES, OPERATIONS

CHROME=shutil.which('google-chrome') or shutil.which('chromium')


class Worksheet(unittest.TestCase):
    def test_audit_failure_does_not_write(self):
        with TemporaryDirectory() as tmp, patch('review_pack.audit',side_effect=ValueError):
            target=Path(tmp)/'result.html'
            with self.assertRaises(ValueError):
                build(None,None,target)
            self.assertFalse(target.exists())

    @unittest.skipUnless(CHROME,'headless Chrome unavailable')
    def test_offline_ui(self):
        template=Path(__file__).with_name('review.html').read_text()
        example=dict(archive='test',runs=['demo'],operations=OPERATIONS,cases=[])
        for mode,title,entry,checks in CASES:
            variants=[dict(name='sample.pdf',pdf='',pages=['']*n)
                      for n in ([4,4] if mode in ('engslots','engclose') else [7])]
            example['cases'].append(dict(id=mode,title=title,entry=entry,checks=checks,variants=variants))
        script="""
        function test(b){if(!b)throw Error('failed')}
        test($('progress').textContent.includes('待核 20'));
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
        test($('progress').textContent.includes('待核 19') && $('summary').textContent.includes('问题 1'));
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
