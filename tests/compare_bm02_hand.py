"""Re-audit the two installed TC-TAP-05 entries on the same frozen package."""
import argparse
from pathlib import Path

from check_drawing import require
from check_installed_bm02 import LH
from compare_bm02 import checked, page


def compare(part, drawing, part_page, drawing_page):
    require(len({row[key] for row in (part,drawing) for key in ('runId','fixtureId')})==4,
            'TC-TAP-05 reused evidence')
    for key in ('part','stock','units','features','revision','engineerHash','templateHash','probeHash'):
        require(part[key]==drawing[key],'TC-TAP-05 different '+key)
    require(part['case']==drawing['case']=='TC-TAP-05' and
            'demo.SLDDRW' not in part['files'] and 'demo.SLDDRW' in drawing['files'],
            'TC-TAP-05 wrong entry')
    require([row['thread'] for row in part['features']]==[
        dict(designation='M10-LH',pitch=1.5,tolerance='6H',depth=15,hand='LH'),
        dict(designation='M8',pitch=1.25,tolerance='6H',depth=15,hand='RH')],
        'TC-TAP-05 wrong handedness or thread specification')
    require(part_page==drawing_page,'TC-TAP-05 different printed page')


def check(stage, part, drawing):
    require((part.name,drawing.name)==LH,'TC-TAP-05 expected part then drawing')
    a,b=checked(stage,part),checked(stage,drawing)
    digest=page(part,a)
    compare(a,b,digest,page(drawing,b))
    return digest


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    for arg in ('stage','part','drawing'):
        parser.add_argument(arg,type=Path)
    print('TC-TAP-05 matching installed entries (300 dpi, gray)',check(**vars(parser.parse_args())))
