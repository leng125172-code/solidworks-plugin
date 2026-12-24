"""Multi-view and counterbore checks for isolated fixtures only."""
from collections import Counter
from pathlib import Path
import json
import re
import subprocess
import sys
import tempfile
from xml.etree import ElementTree as ET
from check_drawing import require
from check_mixed import words, check_pdf


def verify(data,mode):
    require(mode in ('views','bores') and data['mode']==mode and data['phase']=='done'
            and data['revision']=='29.5.1' and data['status']=='passed','run')
    for field in ('loaded','unloaded','exitRequested','closed','exitOk'):
        require(data[field] is True,field)
    for key in ('exitCode','remaining','loadCode','unloadCode'):
        require(type(data[key]) is int and data[key]==0,key)
    require(data['errorReport'] is False and data['observationSeconds']>=10,'monitor')
    t=data['trial']
    require(t['stage']=='passed' and re.fullmatch('[0-9a-f]{32}',t['fixtureId']),'fixture')
    require(t['isoInitial']=='1' and t['isoReopened']=='1','hidden lines mode')
    if mode=='views':
        for key,value in {'beforeDatum':'unchanged','draftDimensions':'17',
                          'existingOutput':'protected','draftPair':'saved','draftSource':'unchanged',
                          'draftReopen':'17','notesRerun':'unchanged','sheetCount':'18',
                          'sideThicknessMm':'8','isoDimensions':'0','positions':'preserved'}.items():
            require(t[key]==value,key)
    else:
        require(t['classified'].split(';')==[
            '-27,13,Counterbore,Front,4,8,3','-10,13,Counterbore,Front,4,8,3',
            '10,13,Counterbore,Rear,4,8,3','27,13,Counterbore,Front,4,8,4',
            '-27,-13,Counterbore,Front,4,10,3','-10,-13,Through,Both,4,0,0',
            '10,-13,Blind,Front,4,0,3'],'bore geometry')
        pilot='<MOD-DIAM>4THRU'
        step=pilot+'<HOLE-SPOT><MOD-DIAM>'
        require(Counter(t['note'+str(i)] for i in range(6))==Counter([
            '2X'+step+'8<HOLE-DEPTH>3',pilot+'REAR<HOLE-SPOT><MOD-DIAM>8<HOLE-DEPTH>3',
            step+'8<HOLE-DEPTH>4',step+'10<HOLE-DEPTH>3',pilot,
            '<MOD-DIAM>4<HOLE-DEPTH>3']),'native callout text')
        require(t['issues']=='0' and t['reopened']=='6+1+0' and t['changedPair']=='4->5','reopen')
    return t['fixtureId']


def check_hidden(path,mode):
    # Poppler's vector export for these A3 fixtures. Restrict to the ISO
    # envelope so dash-dot centrelines elsewhere cannot satisfy this test.
    x,y=(268.8,92.07) if mode=='views' else (284.4,98.32)
    with tempfile.TemporaryDirectory() as folder:
        svg=Path(folder)/'sheet.svg'
        subprocess.run(['pdftocairo','-svg',str(path),str(svg)],check=True)
        counts=Counter()
        for p in ET.parse(svg).iterfind('.//{*}path'):
            m=re.fullmatch(r'matrix[(]([^)]*)[)]',p.get('transform',''))
            if not m:
                continue
            a,b,c,d,tx,ty=map(float,m[1].replace(',',' ').split())
            if abs(tx*25.4/72-x)>19 or abs(297-ty*25.4/72-y)>21:
                continue
            dash=p.get('stroke-dasharray','').split()
            if not dash:
                counts['solidSegments']+=p.get('d','').count(' L ')
            elif len(dash)==2:
                counts['dashed']+=1
                if p.get('d','').count(' L ')>4:
                    counts['curved']+=1
        print(mode,dict(counts))
        require(counts['solidSegments']>=4 and counts['dashed']>=3 and counts['curved']>=1,'iso hidden edges')


def fetch(mode):
    folder=Path(__file__).resolve().parents[1]/'reports'
    fixture=verify(json.loads((folder/(mode+'.log')).read_text(encoding='utf-8-sig')),mode)
    with tempfile.TemporaryDirectory(dir=folder) as tmp:
        dest=Path(tmp)/(mode+'.pdf')
        name='bores.pdf' if mode=='bores' else 'demo-复核/demo-复核.pdf'
        source=f'win11:AppData/Local/SWOffline/fixtures/{fixture}/{name}'
        subprocess.run(['scp','-q','-o','BatchMode=yes',source,str(dest)],check=True)
        check_hidden(dest,mode)
        items=words(dest)
        require(len([b for text,b in items if text=='8' and 240<b[0]<310 and 55<b[1]<130])==1,'side thickness')
        if mode=='views':
            check_pdf(dest)
        else:
            require(sum('反面' in text for text,b in items)==1,'rear marking')
        dest.replace(folder/dest.name)
    print('PASS',mode,'sheet, thickness and native dimensions')


if __name__=='__main__':
    fetch(sys.argv[1])
