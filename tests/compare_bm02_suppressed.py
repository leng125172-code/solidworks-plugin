"""Compare native BM-02 outputs with and without the suppressed third cut."""
import argparse
from pathlib import Path

from check_drawing import require
from check_installed_bm02 import MODE,DRAWING,SUPPRESSED
from compare_bm02 import checked,page


def compare(plain,hidden):
    require((plain['case'],hidden['case'])==('TC-ERR-01','TC-ERR-03') and
            'suppressed' not in plain and hidden.get('suppressed')==[dict(x=170,y=90,diameter=12)],
            'BM-02 wrong suppression specimen')
    for key in ('stock','units','part','revision','templateHash','engineerHash','features'):
        require(plain[key]==hidden[key],'BM-02 suppression changed '+key)
    require(len(plain['features'])==2 and all(item['semantic']=='plain' for item in plain['features']),
            'BM-02 expected two plain holes')
    require(len({r[k] for r in (plain,hidden) for k in ('runId','fixtureId')})==4,
            'BM-02 repeated identity')
    require(set(plain['files'])==set(hidden['files']) and
            plain['files']['demo.SLDPRT']!=hidden['files']['demo.SLDPRT'],'BM-02 reused input')


def check(stage,plain,hidden):
    require((plain.name,hidden.name) in zip((MODE,DRAWING),SUPPRESSED),'BM-02 mismatched entry')
    a,b=checked(stage,plain),checked(stage,hidden)
    compare(a,b)
    digest=page(plain,a)
    require(digest==page(hidden,b),'BM-02 suppressed cut changed the printed page')
    return digest


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    for arg in ('stage','plain','hidden'):
        parser.add_argument(arg,type=Path)
    print('TC-ERR-03: ordinary control and suppressed cut match (300 dpi, gray)',check(**vars(parser.parse_args())))
