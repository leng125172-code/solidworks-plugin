import unittest
from unittest.mock import patch
from check_h13_pair import compare, compare_records, pixels
from hashlib import sha256
from pathlib import Path
from tempfile import TemporaryDirectory


def example(mode, run):
    trial=dict(fixtureId=run*32,partHash='a'*64,h13ViewBoxesMm='110,130,230,220',
               h13Segments='segments',h13CalloutRims='rims',h13X='0,15,45,75,105,120',
               h13Y='0,15,45,75,90',h13HiddenViews='visible/visible/visible',h13Dimensions='23/1/0',
               h13ThreadFirst='H10/H11',h13ReopenedThreadFirst='H10/H11',h13PdfSha256=run*64)
    return dict(mode=mode,trial=trial,runId=run*32,engineerHash='B'*64,templateHash='C'*64,
                h13Template=dict(config='C'*64,source='factory'),revision='29.5.1')


class Pair(unittest.TestCase):
    def setUp(self):
        self.part=example('engh13part','d')
        self.drawing=example('engh13drawing','e')

    def test_independent_deliveries(self):
        compare_records(self.part,self.drawing)
        for key in ('mode','runId','engineerHash','h13Template','templateHash','revision'):
            replacement=self.part[key] if key in ('mode','runId') else 'other'
            with self.subTest(key=key), self.assertRaises(ValueError):
                compare_records(self.part,dict(self.drawing,**{key:replacement}))
        for key in self.part['trial']:
            if key=='h13PdfSha256':
                continue
            changed=dict(self.drawing['trial'])
            changed[key]=self.part['trial'][key] if key=='fixtureId' else 'other'
            with self.subTest(key=key), self.assertRaises(ValueError):
                compare_records(self.part,dict(self.drawing,trial=changed))

    @patch('check_h13_pair.pixels')
    @patch('check_h13_pair.load_delivery')
    def test_layout_mismatch(self,load,pixel):
        load.side_effect=[(self.part,'pkg',None),(self.drawing,'pkg',None)]
        pixel.side_effect=['one','two']
        with patch('builtins.print'),self.assertRaisesRegex(ValueError,'pixels differ'):
            compare(None,None)
        load.side_effect=[(self.part,'pkg',None),(self.drawing,'other',None)]
        with self.assertRaisesRegex(ValueError,'different packages'):
            compare(None,None)

    def test_pdf_identity_and_render(self):
        with TemporaryDirectory() as tmp, patch('check_h13_pair.subprocess.run') as render:
            pdf=Path(tmp)/'sample.pdf'
            pdf.write_bytes(b'changed')
            with self.assertRaisesRegex(ValueError,'PDF changed'):
                pixels(pdf,'f'*64)
            render.assert_not_called()
            render.return_value.stdout=b'P5\n4961 3508\n255\ntruncated'
            with self.assertRaisesRegex(ValueError,'dimensions'):
                pixels(pdf,sha256(b'changed').hexdigest())
