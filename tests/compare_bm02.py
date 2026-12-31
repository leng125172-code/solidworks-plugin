"""Recheck two native BM-02 deliveries from the same menu entry and package."""
from hashlib import sha256
import argparse
import subprocess
import json
from pathlib import Path

from check_drawing import require
from check_installed_bm02 import STEM, audit


def compare(plain, taps):
    # audit() already checks each (x,y,d) against the independent fixture
    # specification, as well as all selected source/output file digests.
    for key in ('case','part','units','stock','revision','engineerHash','templateHash'):
        require(plain[key]==taps[key],'BM-02 different '+key)
    # Test controllers can change while the installed DLL stays frozen.
    require(len({r[key] for r in (plain,taps) for key in ('fixtureId','runId')})==4,
            'BM-02 repeated trial identity')
    require(plain['files'].keys()==taps['files'].keys() and
            set(plain['files'].values()).isdisjoint(taps['files'].values()),
            'BM-02 file overlap or different entry')
    a,b=plain['features'],taps['features']
    require(len(a)==len(b)==2,'BM-02 missing or repeated hole')
    for index,(left,right) in enumerate(zip(a,b)):
        for key in ('type','geometry','view'):
            require(left[key]==right[key],'BM-02 different '+key)
        require(left['semantic']=='plain' and left['thread'] is None,'BM-02 inferred thread')
        require(right['semantic']=='thread' and right['thread']==dict(
            designation=('M6','M8')[index],pitch=(1,1.25)[index],tolerance='6H',depth=15),
            'BM-02 missing or shifted thread design')


def checked(stage,folder):
    require(folder.resolve().parent.parent==stage.resolve(),'BM-02 different staging directory')
    manifest=folder/'features.json'
    require(manifest.is_file() and not manifest.is_symlink(),'BM-02 missing original inventory')
    audit(stage,folder,mode=folder.name)
    return json.loads(manifest.read_bytes())


def check(stage, plain, taps):
    pair=(plain.name,taps.name)
    require(pair in (('engbm02part','engbm02tappart'),('engbm02drawing','engbm02tapdrawing')),
            'BM-02 expected plain then tapped for the same entry')
    rows=[checked(stage,folder) for folder in (plain,taps)]
    compare(*rows)
    return rows


def page(folder,row):
    # Same Poppler invocation for both originals. Disregard PDF timestamps,
    # keep every printed mark, including the frame and title block.
    key=STEM+'.pdf'
    raw=(folder/row['fixtureId']/key).read_bytes()
    require(sha256(raw).hexdigest()==row['files'][key],'BM-02 PDF changed after audit')
    pixels=subprocess.check_output(['pdftoppm','-gray','-singlefile','-r','300','-'],
                                   input=raw,timeout=30)
    require(pixels.startswith(b'P5') and len(pixels)>1000000,'BM-02 incomplete page')
    return sha256(pixels).hexdigest()


def compare_entries(rows,prints):
    require(len(rows)==len(prints)==4,'BM-02 both entries required')
    require(len({row[k] for row in rows for k in ('runId','fixtureId')})==8,
            'BM-02 reused run or fixture')
    for key in ('engineerHash','templateHash','revision','probeHash'):
        require(len({row[key] for row in rows})==1,'BM-02 different '+key)
    for i in (0,1):
        require(rows[i]['features']==rows[i+2]['features'],'BM-02 inconsistent source features')
        require(prints[i]==prints[i+2],'BM-02 different printed pages across entries')
    require(prints[0]!=prints[1],'BM-02 identical plain and tap pages')


def both(stage,plain,taps,drawings):
    require((plain.name,taps.name,*[p.name for p in drawings])==(
        'engbm02part','engbm02tappart','engbm02drawing','engbm02tapdrawing'),
        'BM-02 expected part pair followed by drawing pair')
    rows=check(stage,plain,taps)+check(stage,*drawings)
    prints=[page(folder,row) for folder,row in zip((plain,taps,*drawings),rows)]
    compare_entries(rows,prints)
    return prints[:2]


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    for arg in ('stage','plain','taps'):
        parser.add_argument(arg,type=Path)
    parser.add_argument('--drawings',nargs=2,type=Path,metavar=('PLAIN_DRAWING','TAP_DRAWING'),
                        help='also compare the two seeded drawings with the part pair, at 300 dpi')
    args=parser.parse_args()
    if args.drawings:
        hashes=both(**vars(args))
        print('BM-02: identical printed pages per specimen across entries (300 dpi, gray)',*hashes)
    else:
        check(args.stage,args.plain,args.taps)
    print('BM-02: equal geometry, independent plain and M6/M8 callouts on one installed build')
