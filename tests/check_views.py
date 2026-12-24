"""Multi-view and counterbore checks for isolated fixtures only."""
from collections import Counter
from pathlib import Path
import json
import math
import re
import subprocess
import sys
import tempfile
from xml.etree import ElementTree as ET
from check_drawing import require
from check_mixed import words, check_pdf


def verify(data,mode):
    require(mode in ('views','bores','stepped') and data['mode']==mode and data['phase']=='done'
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
        if mode=='stepped':
            for key,value in {'beforeDatum':'unchanged','protected':'2','draftDimensions':'15',
                              'existingOutput':'protected','draftPair':'saved','draftSource':'unchanged',
                              'draftReopen':'15','notesRerun':'unchanged','sheetCount':'16',
                              'sideThicknessMm':'8','isoDimensions':'0','positions':'preserved','rearHidden':'1',
                              'axis0':'0,13,30,50,67','axis1':'0,12,38'}.items():
                require(t[key]==value,key)
        else:
            require(t['issues']=='0' and t['reopened']=='6+1+0' and t['changedPair']=='4->5','reopen')
    return t['fixtureId']


def rim_lengths(svg):
    # Known A3, front view 1:1. Transform each line segment into sheet mm.
    # A dashed path describes the full underlying arc, including its gaps.
    rings=[(-27,13,4),(-10,13,4),(10,13,4),(27,13,4),(-27,-13,5),
           (-27,13,2),(-10,13,2),(10,13,2),(27,13,2),(-27,-13,2)]
    length={key:Counter() for key in rings}
    for p in ET.parse(svg).iterfind('.//{*}path'):
        m=re.fullmatch(r'matrix[(]([^)]*)[)]',p.get('transform',''))
        if not m or p.get('stroke','none')=='none':
            continue
        dash=p.get('stroke-dasharray','').split()
        if len(dash) not in (0,2):
            continue  # skip centre marks
        style='hidden' if dash else 'visible'
        a,b,c,d,tx,ty=map(float,m[1].replace(',',' ').split())
        prev=None
        for op,x,y in re.findall(r'([ML]) ([-+0-9.eE]+) ([-+0-9.eE]+)',p.get('d','')):
            x,y=float(x),float(y)
            pt=((a*x+c*y+tx)*25.4/72-134.4,297-(b*x+d*y+ty)*25.4/72-166.32)
            if op=='L' and prev and abs(pt[0])<36 and abs(pt[1])<21:
                for key in rings:
                    cx,cy,r=key
                    if all(abs(math.dist(q,(cx,cy))-r)<.18 for q in (prev,pt,((prev[0]+pt[0])/2,(prev[1]+pt[1])/2))):
                        length[key][style]+=math.dist(prev,pt)
            prev=pt
    return length


def check_rims(svg):
    length=rim_lengths(svg)
    for key,styles in length.items():
        style='hidden' if key==(10,13,4) else 'visible'
        other='visible' if style=='hidden' else 'hidden'
        circumference=2*math.pi*key[2]
        require(.93*circumference<=styles[style]<=1.07*circumference and
                styles[other]<.04*circumference,f'{key} expected {style}, got {styles}')
    print('PASS: four solid front outer rims, one hidden rear outer rim, five solid inner rims')


def check_hidden(path,mode):
    # Poppler's vector export for these A3 fixtures. Restrict to the ISO
    # envelope so dash-dot centrelines elsewhere cannot satisfy this test.
    x,y=(268.8,92.07) if mode=='views' else (284.4,98.32)
    with tempfile.TemporaryDirectory() as folder:
        svg=Path(folder)/'sheet.svg'
        subprocess.run(['pdftocairo','-svg',str(path),str(svg)],check=True)
        if mode in ('bores','stepped'):
            check_rims(svg)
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
        if mode=='stepped':
            bottom=sorted((b[0],s) for s,b in items if 86<b[0]<173 and 175<b[1]<205)
            right=sorted((-b[1],s) for s,b in items if 201<b[0]<214 and 108<b[1]<160)
            require([s for _,s in bottom]==['0','13','30','50','67'],'projected X')
            require([s for _,s in right]==['0','12','38'],'projected Y')
            require(sum(s=='80' for s,b in items if 110<b[0]<155)==1,'existing width')
        dest.replace(folder/dest.name)
    print('PASS',mode,'sheet, thickness and native dimensions')


if __name__=='__main__':
    fetch(sys.argv[1])
