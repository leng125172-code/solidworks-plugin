"""Reject swapped sites and cross-run evidence even with real-looking labels."""
from copy import deepcopy
from pathlib import Path
import unittest

from compare_bm02 import both, compare, compare_entries, check, page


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


    def test_independent_entries(self):
        rows=[dict(runId=str(2*i)*32,fixtureId=str(2*i+1)*32,engineerHash='A'*64,
                   templateHash='B'*64,probeHash='C'*64,revision='29.5.1',features=[i%2])
              for i in range(4)]
        compare_entries(rows,'abab')
        for prints in ('abba','aaaa','aba'):
            with self.assertRaises(ValueError):
                compare_entries(rows,prints)
        for k,v in dict(fixtureId=rows[0]['runId'],engineerHash='D'*64,probeHash='E'*64,
                        templateHash='F'*64,features=[0],revision='29.5.0').items():
            with self.subTest(key=k),self.assertRaises(ValueError):
                compare_entries(rows[:3]+[dict(rows[3],**{k:v})],'abab')
        with self.assertRaisesRegex(ValueError,'part pair'):
            both(Path('stage'),Path('engbm02part'),Path('engbm02tappart'),
                 [Path('engbm02tappart'),Path('engbm02drawing')])

    def test_page_checks_bytes_before_render(self):
        from tempfile import TemporaryDirectory
        from check_installed_bm02 import STEM
        with TemporaryDirectory() as directory:
            key=STEM+'.pdf'
            pdf=Path(directory)/'fixture'/key
            pdf.parent.mkdir(parents=True)
            pdf.write_bytes(b'changed')
            with self.assertRaisesRegex(ValueError,'changed after audit'):
                page(Path(directory),dict(files={key:'0'*64},fixtureId='fixture'))

    def test_suppressed_cut_comparison(self):
        from compare_bm02_suppressed import check,compare
        from unittest.mock import patch
        plain=dict(case='TC-ERR-01',stock=[250,150,15],units='mm',part='BM-02',revision='29.5.1',
                   engineerHash='A'*64,templateHash='B'*64,runId='a'*32,fixtureId='b'*32,
                   files={'demo.SLDPRT':'1'*64},features=[dict(semantic='plain',x=x) for x in (35,90)])
        hidden=dict(plain,case='TC-ERR-03',suppressed=[dict(x=170,y=90,diameter=12)],
                    files={'demo.SLDPRT':'2'*64},runId='c'*32,fixtureId='d'*32)
        compare(plain,hidden)
        for k,v in dict(suppressed=[],files=plain['files'],templateHash='C'*64,runId=plain['fixtureId'],
                        features=plain['features']+[dict(semantic='plain',x=170)]).items():
            with self.subTest(field=k),self.assertRaises(ValueError):
                compare(plain,{**hidden,k:v})
        with patch('compare_bm02_suppressed.checked',side_effect=[plain,hidden]), \
             patch('compare_bm02_suppressed.page',side_effect=['control','ghost']):
            with self.assertRaisesRegex(ValueError,'printed page'):
                check(Path('stage'),Path('engbm02part'),Path('engbm02suppressedpart'))
        with self.assertRaisesRegex(ValueError,'entry'):
            check(Path('stage'),Path('engbm02part'),Path('engbm02suppresseddrawing'))


class HandedPair(unittest.TestCase):
    def test_left_and_right_must_survive_both_entries(self):
        from compare_bm02_hand import compare as compare_hand
        first=dict(case='TC-TAP-05',part='BM-02',units='mm',stock=[250,150,15],revision='29.5.1',
                   engineerHash='A'*64,templateHash='B'*64,probeHash='C'*64,runId='a'*32,fixtureId='b'*32,
                   files={'demo.SLDPRT':'1'*64},features=[
                       dict(thread=dict(designation='M10-LH',pitch=1.5,tolerance='6H',depth=15,hand='LH')),
                       dict(thread=dict(designation='M8',pitch=1.25,tolerance='6H',depth=15,hand='RH'))])
        second=dict(first,runId='c'*32,fixtureId='d'*32,files={'demo.SLDPRT':'2'*64,'demo.SLDDRW':'3'*64})
        compare_hand(first,second,'gray','gray')
        for key,value in dict(runId=first['runId'],probeHash='D'*64,files=first['files'],
                              features=first['features'][::-1]).items():
            with self.assertRaises(ValueError):
                compare_hand(first,{**second,key:value},'gray','gray')
        with self.assertRaises(ValueError):
            compare_hand(first,second,'gray','changed')
        # Even a matching pair must not certify two wrong-handed drawings.
        first['features'][0]['thread']['hand']='RH'
        with self.assertRaises(ValueError):
            compare_hand(first,second,'gray','gray')


class DepthPair(unittest.TestCase):
    def test_same_wrong_depth_must_not_pass_both_entries(self):
        from check_installed_bm02 import DEPTH, FINE
        from compare_bm02_hand import compare as compare_threads
        first=dict(case='TC-TAP-02',part='BM-02',units='mm',stock=[250,150,25],revision='29.5.1',
                   engineerHash='A'*64,templateHash='B'*64,probeHash='C'*64,runId='a'*32,fixtureId='b'*32,
                   files={'demo.SLDPRT':'1'*64},features=[
                       dict(type=kind,semantic='thread',view='front',geometry=dict(x=x,y=30,diameter=6.8,**geo),
                            thread=dict(designation='M8',pitch=1.25,tolerance='6H',depth=thread))
                       for kind,x,thread,geo in (
                           ('through-hole',35,25,dict(depth=25,through=True,remaining=0)),
                           ('blind-hole',90,16,dict(depth=20,through=False,remaining=2.957074,
                                                   fullDepth=22.042926,tipAngle=118)))])
        second=dict(first,runId='c'*32,fixtureId='d'*32,files={'demo.SLDPRT':'2'*64,'demo.SLDDRW':'3'*64})
        compare_threads(first,second,'gray','gray',DEPTH)
        for pair in (FINE,DEPTH[::-1],(DEPTH[0],FINE[1])):
            with self.assertRaises(ValueError):
                compare_threads(first,second,'gray','gray',pair)
        for group,key,bad in (('thread','depth',20),('geometry','depth',16),('geometry','remaining',5),
                              ('geometry','through',True),('geometry','fullDepth',20),('geometry','x',35)):
            altered=deepcopy(first['features'])
            altered[1][group][key]=bad
            with self.subTest(group=group,key=key),self.assertRaisesRegex(ValueError,'TC-TAP-02'):
                compare_threads(dict(first,features=altered),dict(second,features=altered),'gray','gray',DEPTH)
        with self.assertRaisesRegex(ValueError,'printed page'):
            compare_threads(first,second,'gray','changed',DEPTH)


class ThinPair(unittest.TestCase):
    def test_both_entries_require_blind_input_and_through_result(self):
        from check_installed_bm02 import THIN
        from compare_bm02_hand import compare as compare_threads
        first=dict(case='TC-TAP-03',part='BM-02',units='mm',stock=[250,150,10],revision='29.5.1',
                   engineerHash='A'*64,templateHash='B'*64,probeHash='C'*64,runId='a'*32,fixtureId='b'*32,
                   files={'demo.SLDPRT':'1'*64},requestedAtX90='M8:blind:15/15',wizardAtX90='M8:blind:10/15',features=[
                       dict(type='through-hole',semantic='thread',view='front',
                            geometry=dict(x=x,y=30,diameter=d,depth=10,through=True,remaining=0),
                            thread=dict(designation=size,pitch=pitch,tolerance='6H',depth=10))
                       for x,d,size,pitch in ((35,5,'M6',1),(90,6.8,'M8',1.25))])
        second=dict(first,runId='c'*32,fixtureId='d'*32,files={'demo.SLDPRT':'2'*64,'demo.SLDDRW':'3'*64})
        compare_threads(first,second,'gray','gray',THIN)
        for key,value in dict(wizardAtX90='M8:through:10/15',stock=[250,150,15]).items():
            with self.assertRaisesRegex(ValueError,'TC-TAP-03'):
                compare_threads({**first,key:value},{**second,key:value},'gray','gray',THIN)
        for group,key,value in (('thread','depth',15),('geometry','depth',19),('geometry','through',False)):
            altered=deepcopy(first['features'])
            altered[1][group][key]=value
            with self.assertRaisesRegex(ValueError,'TC-TAP-03'):
                compare_threads(dict(first,features=altered),dict(second,features=altered),'gray','gray',THIN)


class CompoundPair(unittest.TestCase):
    def test_identical_incorrect_compound_taps_must_fail(self):
        from check_installed_bm02 import COMPOUND, THIN
        from compare_bm02_hand import compare as compare_threads
        first=dict(case='TC-TAP-04',part='BM-02',units='mm',stock=[250,150,15],revision='29.5.1',
                   engineerHash='A'*64,templateHash='B'*64,probeHash='C'*64,runId='a'*32,fixtureId='b'*32,
                   files={'demo.SLDPRT':'1'*64},features=[
                       dict(type='through-hole',semantic='thread',view='front',
                            geometry=dict(x=x,y=30,diameter=5,depth=15,through=True,remaining=0,entry=entry),
                            thread=dict(designation='M6',pitch=1,tolerance='6H',depth=length))
                       for x,length,entry in (
                           (35,14,dict(type='chamfer',diameter=7,depth=1,angle=45)),
                           (90,10,dict(type='protective-counterbore',diameter=10,depth=5)))])
        second=dict(first,runId='c'*32,fixtureId='d'*32,files={'demo.SLDPRT':'2'*64,'demo.SLDDRW':'3'*64})
        compare_threads(first,second,'gray','gray',COMPOUND)
        for pair in (COMPOUND[::-1],THIN,(COMPOUND[0],THIN[1])):
            with self.assertRaises(ValueError):
                compare_threads(first,second,'gray','gray',pair)
        for index,group,key,value in ((0,'thread','depth',15),(1,'thread','depth',14),(1,'thread','pitch',1.25),
                                      (0,'geometry','diameter',7),(1,'geometry','diameter',10),
                                      (1,'geometry','through',False),(1,'geometry','remaining',5),
                                      (0,'entry','type','countersink'),(0,'entry','angle',90),
                                      (1,'entry','depth',10),(1,'entry','diameter',5)):
            altered=deepcopy(first['features'])
            row=altered[index]
            target=row['geometry']['entry'] if group=='entry' else row[group]
            target[key]=value
            with self.subTest(index=index,group=group,key=key),self.assertRaisesRegex(ValueError,'TC-TAP-04'):
                compare_threads(dict(first,features=altered),dict(second,features=altered),'gray','gray',COMPOUND)
        with self.assertRaisesRegex(ValueError,'printed page'):
            compare_threads(first,second,'gray','other',COMPOUND)
