"""Check G02/G03 preview evidence independently from delivery and printing."""
import json
from pathlib import Path
import sys

from check_channel import check_preview_session
from check_drawing import require


MODES=('teeslot','partteeslot','dovetail','partdovetail')


def check_report(data, mode):
    require(mode in MODES,'undercut mode')
    trial=check_preview_session(data,mode)
    tee=mode in ('teeslot','partteeslot')
    expected=dict(grooveDiscard='clean',grooveAssociations='checked',grooveViews='4',grooveSectionMm2='480.000' if tee else '507.050',
                  grooveModel='G02' if tee else 'G03',
                  grooveFront='10,15,40,66' if tee else '12,14,40,66',
                  grooveSide='6,11,16,20' if tee else '8,16',
                  grooveAngle='none' if tee else '60')
    for key,value in expected.items():
        require(trial.get(key)==value,key)


if __name__=='__main__':
    mode=sys.argv[1]
    require(mode in MODES,'undercut mode')
    path=Path(__file__).resolve().parents[1]/'reports'/(mode+'.log')
    data=json.loads(path.read_text(encoding='utf-8-sig'))
    check_report(data,mode)
    print('PASS preview only',data['trial']['grooveModel'],mode,data['runId'],data['probeHash'])
