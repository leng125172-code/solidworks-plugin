"""Verify native hole callouts, repeat execution and a shared-coordinate model change."""
import json
from pathlib import Path
import re
import subprocess
from offline_host import host_alias
import tempfile

from check_drawing import require
from check_mixed import check_pdf, check_gb_frame, words
from check_views import check_hidden
from check_slots import segments
import math


def check(report,mode='holes'):
    require(mode in ('holes','frompart') and report['mode']==mode and report['status']=='passed' and report['phase']=='done'
            and report['revision']=='29.5.1','session')
    for field in ('loaded','unloaded','exitRequested','closed','exitOk'):
        require(report[field] is True,field)
    for key in ('exitCode','remaining','loadCode','unloadCode'):
        require(type(report[key]) is int and report[key]==0,key)
    require(report['errorReport'] is False and report['observationSeconds']>=10,'monitor')
    t=report['trial']
    expected={'stage':'passed','beforeDatum':'unchanged','draftDimensions':'18',
                      'existingOutput':'protected','draftPair':'saved','draftSource':'unchanged',
                      'draftReopen':'18','notesRerun':'unchanged',
                      'positions':'preserved','sheetCount':'19',
                      'sideThicknessMm':'8','isoInitial':'1','isoReopened':'1','isoDimensions':'0',
                      'holeScales':'2/2/0.8','sheetMm':'420x297'}
    if mode=='frompart':
        expected.update(entryPoint='SLDPRT',draftDiscard='clean')
        require(report.get('probeCleanup') is True and report.get('eventCheck')=='clear' and
                report.get('remainingPids')==[] and report.get('monitorPids')==[],'cleanup')
    else:
        expected.update(reload='0',countChange='6->7 rejected',changedDrawing='unchanged')
    for key,value in expected.items():
        require(t[key]==value,key)
    require(re.fullmatch('[0-9a-f]{32}',t['fixtureId']),'fixture id')
    return t['fixtureId']


def check_outlines(lines):
    # GB A3, top-left origin, mm. Require actual 2:1 projections on paper.
    edges=list(lines)
    for left,right in [(86,246),(345,361)]:
        for x in (left,right):
            require(any(math.dist(a,(x,55))<.3 and math.dist(b,(x,155))<.3
                        for a,b in edges),'missing 100 mm vertical contour')
        for y in (55,155):
            require(any(math.dist(a,(left,y))<.3 and math.dist(b,(right,y))<.3
                        for a,b in edges),'incorrect projected width')


def check_sheet(path):
    check_pdf(path)
    items=words(path)
    check_gb_frame(items)
    require([s for s,b in items if 323<b[0]<383 and 12<b[1]<55]==['8'],'side thickness')
    check_hidden(path,'holes')
    with tempfile.TemporaryDirectory() as folder:
        svg=Path(folder)/'sheet.svg'
        subprocess.run(['pdftocairo','-svg',str(path),str(svg)],check=True)
        check_outlines(segments(svg))


if __name__=='__main__':
    import argparse
    parser=argparse.ArgumentParser()
    parser.add_argument('mode',choices=('holes','frompart'),nargs='?',default='holes')
    mode=parser.parse_args().mode
    folder=Path(__file__).resolve().parents[1]/'reports'
    fixture=check(json.loads((folder/f'{mode}.log').read_text(encoding='utf-8-sig')),mode)
    with tempfile.TemporaryDirectory(dir=folder) as tmp:
        dest=Path(tmp)/'holes.pdf'
        source=f'{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}/demo-复核/demo-复核.pdf'
        subprocess.run(['scp','-q','-o','BatchMode=yes',source,str(dest)],check=True)
        check_sheet(dest)
        dest.replace(folder/f'{mode}.pdf')
    print('PASS',mode,'menu delivery, projections, hole groups and reopen')
