"""Reject swapped sites and cross-run evidence even with real-looking labels."""
from copy import deepcopy
from pathlib import Path
import unittest

from compare_bm02 import compare, check


class MatchedPair(unittest.TestCase):
    def test_matched(self):
        plain=dict(case='TC-ERR-01',part='BM-02',units='mm',stock=[250,150,15],revision='29.5.1',
                   engineerHash='A'*64,templateHash='B'*64,runId='a'*32,fixtureId='b'*32,
                   files={'drawing':'1'*64,'pdf':'2'*64},features=[
                       dict(type='through-hole',view='front',geometry=dict(x=x,y=30,diameter=d),
                            semantic='plain',thread=None) for x,d in ((35,5),(90,6.8))])
        taps=deepcopy(plain)
        taps.update(runId='c'*32,fixtureId='d'*32,files={'drawing':'3'*64,'pdf':'4'*64})
        for row,label,pitch in zip(taps['features'],('M6','M8'),(1,1.25)):
            row.update(semantic='thread',thread=dict(designation=label,pitch=pitch,tolerance='6H',depth=15))
        compare(plain,taps)
        for key,value in dict(templateHash='C'*64,engineerHash='C'*64,runId='b'*32,
                              files={'drawing':'3'*64,'pdf':'1'*64},features=taps['features'][:1]).items():
            with self.subTest(key=key),self.assertRaises(ValueError):
                compare(plain,{**taps,key:value})
        for key,value in dict(thread=taps['features'][1]['thread'],geometry=dict(x=34,y=30,diameter=5)).items():
            wrong=deepcopy(taps)
            wrong['features'][0][key]=value
            with self.assertRaises(ValueError):
                compare(plain,wrong)
        with self.assertRaises(ValueError):
            compare(taps,plain)
        with self.assertRaisesRegex(ValueError,'same entry'):
            check(Path('stage'),Path('engbm02drawing'),Path('engbm02tappart'))
