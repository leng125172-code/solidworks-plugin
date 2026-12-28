"""P05/P06 native preview evidence only. Do not award delivery or print credit."""
import json
import re
import sys
from pathlib import Path
from check_mixed import check_shutdown, require


def check_native_session(data, mode):
    require(data['mode']==mode and data['revision']=='29.5.1'
            and data['phase']=='done' and data['status']=='passed','native session')
    check_shutdown(data)
    require(data['probeCleanup'] is True and data['monitorPids']==[] and type(data['monitorsBefore']) is int
            and data['monitorsBefore']==0
            and type(data['monitorCorePercent']) in (int,float) and 0<=data['monitorCorePercent']<50,'monitor')
    t=data['trial']
    for key,value,n in [('fixture',t['fixtureId'],32),('run',data['runId'],32),('DLL',data['probeHash'],64)]:
        require(re.fullmatch('[a-fA-F0-9]{%d}'%n,value),key)
    require(t.get('stage')=='passed','native stage')
    require(t.get('entryPoint')==('SLDPRT' if mode.startswith('part') else 'SLDDRW'),'entry point')
    require(not any(k in t for k in ('error','draftIssue','reason')),'native diagnostics')
    return t


def check_preview_session(data, mode):
    t=check_native_session(data,mode)
    require(t.get('delivery')=='blocked','preview only')
    require('draftPair' not in t and 'draftReopen' not in t,'preview diagnostics')
    return t


def check_report(data, mode):
    require(mode in ('deepchannel','partdeepchannel','crosschannel','partcrosschannel'),'channel mode')
    t=check_preview_session(data,mode)
    cross='cross' in mode
    expected=dict(channelModel='P06' if cross else 'P05',channelSectionPlane='XY' if cross else 'XZ',
                  channelViews='5' if cross else '4',channelCut='axis',channelAreasMm2='540,540,540,540' if cross else '396,396',channelDiscard='clean',
                  channelValues='40,66|4,8,16,20'+('|6,8,33' if cross else ''))
    for key,value in expected.items():
        require(t.get(key)==value,key)


if __name__=='__main__':
    mode=sys.argv[1]
    data=json.loads((Path(__file__).resolve().parents[1]/'reports'/(mode+'.log')).read_text(encoding='utf-8-sig'))
    check_report(data,mode)
    print('PASS preview only',data['trial']['channelModel'],mode,data['runId'],data['probeHash'])
