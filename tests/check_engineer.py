"""Require evidence from the installed product, independent of probe marker files."""
import hashlib
import json
import re
from pathlib import Path
from check_drawing import require


def verify_product(data,mode,digest):
    require(mode in ('engmenu','engholes','engslots') and data['mode']==mode and
            data['status']=='passed' and data['phase']=='done' and data['revision']=='29.5.1','product session')
    require(re.fullmatch('[A-F0-9]{64}',digest) and data['engineerHash']==digest and
            digest!=data['probeHash'],'installed assembly')
    for key in ('loaded','unloaded','exitRequested','closed','exitOk','probeCleanup'):
        require(data[key] is True,key)
    for key in ('beforeUnload','beforeClose','remaining','exitCode','loadCode','unloadCode'):
        require(type(data[key]) is int and data[key]==0,key)
    require(type(data['monitorCorePercent']) in (int,float) and 0<=data['monitorCorePercent']<50 and
            data['monitorsBefore']==0 and 'timeout' not in data,'performance monitor')
    require(data['errorReport'] is False and data['eventCheck']=='clear' and not data.get('faults')
            and data['remainingPids']==data['monitorPids']==[] and data['observationSeconds']>=10,'exit evidence')
    trial=data['trial']
    require(trial['stage']=='passed' and trial['commandIds']==data['commandIds'],'menu identity')
    ids=data['commandIds'].split(',')
    require(len(ids)==3 and all(re.fullmatch('[1-9][0-9]{0,4}',i) and int(i)<=65535 for i in ids) and len(set(ids))==3,'menu commands')
    if mode=='engmenu':
        require(trial['settings']=='opened-cancelled','settings')
    elif mode=='engholes':
        require(trial['reviewMenu']=='opened-closed','review')
    else:
        require(trial['entryPoint']=='SLDPRT','part')


if __name__=='__main__':
    import sys
    mode=sys.argv[1]
    root=Path(__file__).resolve().parents[1]/'reports'
    report=json.loads((root/(mode+'.log')).read_text(encoding='utf-8-sig'))
    verify_product(report,mode,hashlib.sha256((Path(sys.argv[2])/'SWPlateAssistant.dll').read_bytes()).hexdigest().upper())
    print('PASS installed commands and clean exit',mode)
