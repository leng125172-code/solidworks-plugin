"""Recheck two native BM-02 deliveries from the same menu entry and package."""
import argparse
import json
from pathlib import Path

from check_drawing import require
from check_installed_bm02 import audit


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


def check(stage, plain, taps):
    pair=(plain.name,taps.name)
    require(pair in (('engbm02part','engbm02tappart'),('engbm02drawing','engbm02tapdrawing')),
            'BM-02 expected plain then tapped for the same entry')
    rows=[]
    for folder in (plain,taps):
        require(folder.resolve().parent.parent==stage.resolve(),'BM-02 different staging directory')
        manifest=folder/'features.json'
        require(manifest.is_file() and not manifest.is_symlink(),'BM-02 missing original inventory')
        audit(stage,folder,mode=folder.name)
        rows.append(json.loads(manifest.read_bytes()))
    compare(*rows)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    for arg in ('stage','plain','taps'):
        parser.add_argument(arg,type=Path)
    check(**vars(parser.parse_args()))
    print('BM-02: equal geometry, independent plain and M6/M8 callouts on one installed build')
