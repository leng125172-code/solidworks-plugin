"""B01–B10 native preview and pair reopen evidence, without print or visual credit."""
import json
import math
from pathlib import Path
import sys

from check_channel import check_native_session, check_preview_session
from check_drawing import require
from layered_pdf import anchors, collect, FILES


PAIR_MODES=('layeredpair','partlayeredpair')
MODES=('layered','partlayered')+PAIR_MODES
EXPECTED=dict(
    layeredModel='B01-B10', layeredViews='8',
    layeredCuts='A:2|B:5|C:6,9|D:7', layeredHatches='2,1,3,3',
    layeredDepths='6,(10)|7,(9)|4,5,(11)|5,6,(5)',
    layeredCoordinates='6,6,2,2', layeredAngles='30,60',
    layeredWindowRadius='4-R4贯穿', layeredSlotCenter='75,100',
    layeredCollision='protected', layeredAssociations='checked',
    layeredScales='1,1,0.5,0.4|0.5,0.5,0.5,0.5')


def check_report(data, mode):
    require(mode in MODES,'layered mode')
    require(isinstance(data,dict) and isinstance(data.get('trial'),dict),'layered session')
    try:
        if mode in PAIR_MODES:
            trial=check_native_session(data,mode)
            anchors(trial)
            require(trial.get('delivery')=='published','delivery')
            require(trial.get('draftPair')=='saved','draftPair')
            require(trial.get('draftReopen')=='checked','draftReopen')
            require(trial.get('layeredReopenDigest')=='checked','layeredReopenDigest')
            require('layeredDiscard' not in trial,'unexpected layeredDiscard')
        else:
            trial=check_preview_session(data,mode)
            require(not any(key in trial for key in (*FILES.values(),'layeredText','layeredReopenDigest')),'unexpected pair artifacts')
            require(trial.get('layeredDiscard')=='clean','layeredDiscard')
        seconds=data['observationSeconds']
        require(type(seconds) in (int,float) and math.isfinite(seconds),'observation period')
        require(all(int(code,16)!=0 for code in (data['runId'],data['probeHash'],trial['fixtureId'])),
                'empty identifier')
    except (KeyError,TypeError,OverflowError) as error:
        raise ValueError('Malformed layered session') from error
    require(all(isinstance(v,str) for v in trial.values()),'layered string fields')
    for key,value in EXPECTED.items():
        require(trial.get(key)==value,key)


def unique_fields(items):
    result={}
    for key,value in items:
        require(key not in result,'duplicate '+key)
        result[key]=value
    return result


def check_log(reports, mode):
    require(mode in MODES,'layered mode')
    raw=(reports/(mode+'.log')).read_bytes()
    data=json.loads(raw.decode('utf-8-sig'),object_pairs_hook=unique_fields)
    check_report(data,mode)
    # sw.sh copies the SSH output to the latest log verbatim on success.
    archived=reports/'runs'/(mode+'-'+data['runId'])/'output.log'
    require(archived.is_file() and archived.read_bytes()==raw,'archived trial mismatch')
    return data


if __name__=='__main__':
    mode=sys.argv[1]
    data=check_log(Path(__file__).resolve().parents[1]/'reports',mode)
    if mode in PAIR_MODES:
        count=collect(Path(__file__).resolve().parents[1]/'reports',data)
        print('Matched PDF labels',count)
    print('PASS pair reopened' if mode in PAIR_MODES else 'PASS preview only',
          data['trial']['layeredModel'],mode,data['runId'],data['probeHash'])
