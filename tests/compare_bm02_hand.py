"""Re-audit both installed entries for one BM-02 thread specimen."""
import argparse
from pathlib import Path

from check_drawing import require
from check_installed_bm02 import COMPOUND, DEPTH, FINE, LH, THIN, case_id
from compare_bm02 import checked, page


def _depth_geometry(features):
    return features==[
        dict(type='through-hole',semantic='thread',view='front',
             geometry=dict(x=35,y=30,diameter=6.8,depth=25,through=True,remaining=0),
             thread=dict(designation='M8',pitch=1.25,tolerance='6H',depth=25)),
        dict(type='blind-hole',semantic='thread',view='front',
             geometry=dict(x=90,y=30,diameter=6.8,depth=20,through=False,remaining=2.957074,
                           tipAngle=118,fullDepth=22.042926),
             thread=dict(designation='M8',pitch=1.25,tolerance='6H',depth=16))]


def _case(pair):
    require(pair in (LH,FINE,DEPTH,THIN,COMPOUND),'BM-02 expected part then drawing of the same specimen')
    return case_id(pair[0])


def compare(part, drawing, part_page, drawing_page, pair=LH):
    case=_case(pair)
    require(len({row[key] for row in (part,drawing) for key in ('runId','fixtureId')})==4,
            case+' reused evidence')
    for key in ('part','stock','units','features','revision','engineerHash','templateHash','probeHash'):
        require(part[key]==drawing[key],case+' different '+key)
    require(part['case']==drawing['case']==case and
            'demo.SLDDRW' not in part['files'] and 'demo.SLDDRW' in drawing['files'],
            case+' wrong entry')
    if pair==COMPOUND:
        expected=[dict(type='through-hole',semantic='thread',view='front',
                       geometry=dict(x=x,y=30,diameter=5,depth=15,through=True,remaining=0,entry=entry),
                       thread=dict(designation='M6',pitch=1,tolerance='6H',depth=length))
                  for x,length,entry in (
                      (35,14,dict(type='chamfer',diameter=7,depth=1,angle=45)),
                      (90,10,dict(type='protective-counterbore',diameter=10,depth=5)))]
        require(part['part']=='BM-02' and part['stock']==[250,150,15] and part['units']=='mm' and
                part['features']==expected,case+' wrong compound tap, entry or pilot')
    elif pair==THIN:
        expected=[dict(type='through-hole',semantic='thread',view='front',
                       geometry=dict(x=x,y=30,diameter=d,depth=10,through=True,remaining=0),
                       thread=dict(designation=size,pitch=pitch,tolerance='6H',depth=10))
                  for x,d,size,pitch in ((35,5,'M6',1),(90,6.8,'M8',1.25))]
        require(part['stock']==[250,150,10] and part['units']=='mm' and part['features']==expected and
                part.get('requestedAtX90')==drawing.get('requestedAtX90')=='M8:blind:15/15' and
                part.get('wizardAtX90')==drawing.get('wizardAtX90')=='M8:blind:10/15',
                case+' wrong stock, Wizard depth or through tap')
    elif pair==DEPTH:
        require(part['stock']==[250,150,25] and part['units']=='mm' and _depth_geometry(part['features']),
                case+' wrong stock, pilot, thread depth or remaining material')
    else:
        if pair==FINE:
            expected=[dict(designation='M10X1.25',pitch=1.25,tolerance='6H',depth=15),
                      dict(designation='M12X1.5',pitch=1.5,tolerance='6H',depth=15)]
        else:
            expected=[dict(designation='M10-LH',pitch=1.5,tolerance='6H',depth=15,hand='LH'),
                      dict(designation='M8',pitch=1.25,tolerance='6H',depth=15,hand='RH')]
        require([row['thread'] for row in part['features']]==expected,
                case+' wrong handedness or thread specification')
    require(part_page==drawing_page,case+' different printed page')


def check(stage, part, drawing):
    pair=(part.name,drawing.name)
    _case(pair)
    a,b=checked(stage,part),checked(stage,drawing)
    digest=page(part,a)
    compare(a,b,digest,page(drawing,b),pair)
    return digest


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    for arg in ('stage','part','drawing'):
        parser.add_argument(arg,type=Path)
    args=parser.parse_args()
    print(_case((args.part.name,args.drawing.name)),'matching installed entries (300 dpi, gray)',check(**vars(args)))
