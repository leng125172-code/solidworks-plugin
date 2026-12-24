"""Verify a disposable, native waist-slot run. Only fetch from its fixture ID."""
from pathlib import Path
import json
import re
import subprocess
import tempfile

from check_drawing import require
from check_mixed import words

def verify(data):
    require(data['mode']=='slots' and data['revision']=='29.5.1' and
            data['phase']=='done' and data['status']=='passed','session')
    for field in ('exitOk','exitRequested','closed','loaded','unloaded'):
        require(data[field] is True,field)
    for key in ('exitCode','remaining','loadCode','unloadCode'):
        require(type(data[key]) is int and data[key]==0,key)
    require(data['errorReport'] is False and data['observationSeconds']>=10,'monitor')
    trial=data['trial']
    require(re.fullmatch('[0-9a-f]{32}',trial['fixtureId']),'fixture')
    for key,value in dict(stage='passed',beforeDatum='unchanged',draftDimensions='7',
            existingOutput='protected',draftPair='saved',draftSource='unchanged',
            draftReopen='7',slotRepeat='unchanged',sheetCount='8',sideThicknessMm='8',
            isoDimensions='0',positions='preserved',isoInitial='1',isoReopened='1',
            draftDiscard='clean',axis0='0,28,52',axis1='0,25').items():
        require(trial[key]==value,key)
    return trial['fixtureId']

def check_labels(items):
    def region(x0,x1,y0,y1):
        return [(s,x,y) for s,(x,y,_,_) in items if x0<x<x1 and y0<y<y1]
    require([s for s,x,y in sorted(region(78,212,174,205),key=lambda v:v[1])]==['0','28','52'],'X centres')
    require([s for s,x,y in sorted(region(266,293,88,165),key=lambda v:-v[2])]==['0','25'],'Y centres')
    require([s for s,x,y in region(150,182,15,44)]==['80'],'original width')
    require([s for s,x,y in region(322,356,14,55)]==['8'],'thickness')
    require(''.join(s for s,x,y in sorted(region(46,85,70,140),key=lambda v:-v[2]))=='10贯穿','slot width')

if __name__=='__main__':
    folder=Path(__file__).resolve().parents[1]/'reports'
    fixture=verify(json.loads((folder/'slots.log').read_text(encoding='utf-8-sig')))
    with tempfile.TemporaryDirectory(dir=folder) as tmp:
        pdf=Path(tmp)/'slots.pdf'
        source=f'win11:AppData/Local/SWOffline/fixtures/{fixture}/demo-复核/demo-复核.pdf'
        subprocess.run(['scp','-q','-o','BatchMode=yes',source,str(pdf)],check=True)
        check_labels(words(pdf))
        pdf.replace(folder/pdf.name)
    print('PASS native slot width, coordinates, protected original, repeat, reopen and exit')
