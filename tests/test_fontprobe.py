import json
from pathlib import Path
import unittest

from check_fontprobe import inspect_pdf, verify


class FontProbeTests(unittest.TestCase):
    root=Path(__file__).resolve().parents[1]/'reports'

    def test_review_matches_native_export_defect(self):
        data=json.loads((self.root/'fontprobe.log').read_text(encoding='utf-8-sig'))
        t=verify(data)
        for tag in ('control','localized','english','restore'):
            path=self.root/'fontprobe'/t['fixtureId']/(tag+'.pdf')
            size=int(t[tag].split('/')[-1])
            inspect_pdf(path,tag,size)
            with self.subTest(tag=tag), self.assertRaises(ValueError):
                inspect_pdf(path,'localized' if tag in ('control','restore') else 'control',size)
            with self.subTest(tag=tag), self.assertRaises(ValueError):
                verify({**data,'trial':{**t,tag+'Guard':'missing'}})
        for key in ('overrideGuard','overrideRestore'):
            with self.subTest(key=key), self.assertRaises(ValueError):
                verify({**data,'trial':{**t,key:'missing'}})
        with self.assertRaises(ValueError):
            verify({**data,'probeCleanup':False})
