"""Reproduce the local PDF omission only on isolated, non-deliverable fixtures."""
import json
from pathlib import Path
import re
import subprocess
import tempfile
from check_drawing import require
from check_mixed import words
from offline_host import host_alias


def verify(data):
    require(data['mode']=='fontprobe' and data['phase']=='done' and data['status']=='passed'
            and data['revision']=='29.5.1' and data['trial']['stage']=='passed','session')
    for key in ('loaded','unloaded','closed','exitRequested','exitOk','probeCleanup'):
        require(data[key] is True,key)
    for key in ('loadCode','unloadCode','exitCode','remaining','beforeClose','monitorsBefore'):
        require(type(data[key]) is int and data[key]==0,key)
    require(data['eventCheck']=='clear' and data['errorReport'] is False and data['observationSeconds']>=10
            and data['monitorPids']==data['remainingPids']==[] and not data.get('faults')
            and 'timeout' not in data and 0<=data['monitorCorePercent']<50,'shutdown')
    t=data['trial']
    require(re.fullmatch('[a-f0-9]{32}',t['fixtureId']),'fixture')
    require(t.get('overrideGuard')=='located' and t.get('overrideRestore')=='clear','individual callout override')
    for tag in ('control','localized','english','restore'):
        require(t[tag+'Guard']==('allowed' if tag in ('control','restore') else 'blocked'),tag+' guard')
        require(re.fullmatch('True/0/0/[1-9][0-9]*',t[tag]),tag+' native export')
    return t


def inspect_pdf(path,tag,size):
    require(path.stat().st_size==size,'export size')
    fonts=subprocess.check_output(['pdffonts',path],text=True)
    text=[s for s,(x,y,_,_) in words(path) if 40<x<280 and 30<y<170]
    if tag in ('control','restore'):
        require(text==['80','10','贯穿'] and '+SimSun ' in fonts,'control text or font')
    else:
        require(text==['80'] and '+Arial ' in fonts,'expected omission changed, inspect output manually')


if __name__=='__main__':
    root=Path(__file__).resolve().parents[1]/'reports'
    t=verify(json.loads((root/'fontprobe.log').read_text(encoding='utf-8-sig')))
    out=root/'fontprobe'/t['fixtureId']
    out.mkdir(parents=True,exist_ok=True)
    with tempfile.TemporaryDirectory(dir=out) as tmp:
        for tag in ('control','localized','english','restore'):
            path=Path(tmp)/(tag+'.pdf')
            remote=f"{host_alias()}:AppData/Local/SWOffline/fixtures/{t['fixtureId']}/{path.name}"
            subprocess.run(['scp','-q','-o','BatchMode=yes',remote,path],check=True)
            inspect_pdf(path,tag,int(t[tag].split('/')[-1]))
        for path in Path(tmp).glob('*.pdf'):
            path.replace(out/path.name)
    print('PASS: reproduced omission in diagnostic PDFs, both blocked by review, controls intact',out)
