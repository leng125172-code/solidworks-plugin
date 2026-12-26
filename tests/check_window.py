"""Check the disposable GB A3 through window, including the linked resize."""
import json
import math
import argparse
from io import BytesIO
import xml.etree.ElementTree as ET
import re
import subprocess
import tempfile
from pathlib import Path

from check_drawing import require
from check_mixed import check_gb_frame, words
from check_slots import segments
from check_views import rim_lengths, check_hidden
from offline_host import host_alias


def verify(data,mode='window'):
    require(mode in ('window','panel','partwindow','partpanel','engpanel','engpartpanel'),'unsupported fixture')
    for key,value in dict(mode=mode,phase='done',status='passed',revision='29.5.1',
                          eventCheck='clear',remainingPids=[],monitorPids=[]).items():
        require(data.get(key)==value,key)
    for key in ('loaded','unloaded','closed','exitOk','exitRequested','probeCleanup'):
        require(data.get(key) is True,key)
    for key in ('loadCode','unloadCode','exitCode','remaining','monitorsBefore','beforeClose'):
        require(type(data.get(key)) is int and data[key]==0,key)
    require(data.get('errorReport') is False and data.get('observationSeconds',0)>=10
            and not data.get('faults') and 'timeout' not in data,'exit observation')
    cpu=data.get('monitorCorePercent')
    require(type(cpu) in (int,float) and 0<=cpu<50,'monitor CPU')
    mode=mode.removeprefix('eng')
    t=data['trial']
    require(re.fullmatch('[0-9a-f]{32}',t['fixtureId']),'fixture')
    expected=dict(stage='passed',reload='0',sheetMm='420x297',isoInitial='1',isoReopened='1',
                  positions='preserved',isoDimensions='0',beforeDatum='unchanged',draftDiscard='clean',
                  draftDimensions='13',draftReopen='13',sheetCount='14',sideThicknessMm='8',
                  existingOutput='protected',draftSource='unchanged',draftPair='saved',
                  axis0='0,15,26,54,65',axis1='0,9,35,41,50',windowLabel='4-R4THRU',radiusStyle='2',radiusAngle='0',
                  slotHoles='2X<MOD-DIAM>6THRU',leaderX='15',slotRepeat='unchanged',
                  changedAxis0='0,15,25,55,65',changedAxis1='0,8,35,42,50',linkedWindow='R4->R5')
    if mode in ('panel','partpanel'):
        expected.update(draftDimensions='17',draftReopen='17',sheetCount='18',
                        axis1='0,9,15,25,35,41,50',changedAxis1='0,8,15,25,35,42,50',
                        slotHoles='<MOD-DIAM>6THRU')
        notes=['<MOD-DIAM>6THRU']+['2X<MOD-DIAM>6THRU'+face+'<HOLE-SPOT><MOD-DIAM>10<HOLE-DEPTH>3'
                                   for face in ('','REAR')]
        require(sorted(t.get('panelNotes','').split('|'))==sorted(notes),'panel notes')
    if mode in ('partwindow','partpanel'):
        del expected['reload']
        expected.update(entryPoint='SLDPRT',holeScales='2/2/0.8',styleHeights='4',
                        styleDimensions=expected['sheetCount'],windowSource='unchanged')
    for key,value in expected.items():
        require(t.get(key)==value,key)
    return t['fixtureId']


def check_panel_rims(svg):
    rings=[(x,y,r) for x in (-25,25) for y in (-10,10) for r in (3,5)]+[(-25,0,3)]
    for (x,y,r),length in rim_lengths(svg,True,rings).items():
        style='hidden' if x>0 and r==5 else 'visible'
        other='visible' if style=='hidden' else 'hidden'
        total=2*math.pi*r
        require(.93*total<=length[style]<=1.07*total and length[other]<.04*total,
                f'panel rim {(x,y,r)} expected {style}, got {length}')


def check_labels(items,r,panel=False):
    def region(x0,x1,y0,y1):
        return [(s,x,y) for s,(x,y,_,_) in items if x0<x<x1 and y0<y<y1]
    def row(*bounds):
        return ''.join(s for s,x,y in sorted(region(*bounds),key=lambda v:v[1])).replace(' ','')
    xs=sorted(region(78,260,174,205),key=lambda v:v[1])
    ys=sorted(region(266,293,48,165),key=lambda v:-v[2])
    require([s for s,x,y in xs]==['0','15',str(30-r),str(50+r),'65'],'X window sides')
    require([s for s,x,y in ys]==['0',str(13-r),*(['15','25'] if panel else []),'35',str(37+r),'50'],'Y window sides')
    require(row(150,182,15,38)=='80' and row(322,356,14,55)=='8','outer dimensions')
    require(row(20,79,70,155)==('6贯穿' if panel else '2x6贯穿'),'through holes')
    if panel:
        for left,right,split,lower in [(20,65,37,'103'),(254,306,42,'反面103')]:
            require(row(left,right,split-5,split)=='2x6贯穿','counterbore count and pilot')
            require(row(left,right,split,split+5)==lower,'counterbore face, diameter and depth')
        require(all(y1+.75<105 or y0>105+.75 for _,(x,y0,_,y1) in items
                    if 138<x<194 and 73<y0<137),'radius overlaps Y25 witness')
    parts=sorted(region(138,194,73,137),key=lambda v:v[1])
    require([s for s,x,y in parts]==[f'4-R{r}','贯穿'] and abs(parts[0][2]-parts[1][2])<.1,
            'horizontal radius and through label')


def check_rear_leader(lines):
    # Sheet mm. Trace the leader from the hidden Ø10 rim at (216,85)
    # past the lower end of the overall width extension (246,55).
    lines=list(lines)
    leaders=[(a,b) for a,b in lines if abs(math.dist(a,(216,85))-10)<.3
             and 254<b[0]<280 and 35<b[1]<49]
    require(len(leaders)==1,'rear leader from hidden rim')
    (x,y),(u,v)=leaders[0]
    require(y+(v-y)*(246-x)/(u-x)>55.75,'rear leader crosses width extension')
    require(any(math.dist(a,(u,v))<.3 and abs(b[1]-v)<.3 and b[0]>u+20
                for a,b in lines),'rear leader shelf')


def check_geometry(lines,r):
    # Native model projected at 2:1 on A3. PDF coordinates start at top left.
    lines=list(lines)
    def edge(a,b):
        require(sum(math.dist(u,a)<.3 and math.dist(v,b)<.3 for u,v in lines)==1,
                f'window segment {a} {b}')
    for sign in (-1,1):
        x=166+sign*(20+2*r)
        y=105+sign*(24+2*r)
        edge((x,81),(x,129))
        edge((146,y),(186,y))
        for direction in (-1,1):
            center=(166+sign*20,105+direction*24)
            length=0
            for a,b in lines:
                if not all(abs(math.dist(p,center)-2*r)<.2 for p in (a,b)):
                    continue
                require(all((p[0]-center[0])*sign>=-.2 and (p[1]-center[1])*direction>=-.2 for p in (a,b)),
                        'unexpected arc extension')
                length+=math.dist(a,b)
            require(.94*math.pi*r<length<1.06*math.pi*r,f'corner {center} arc length {length}')


def side_edges(lines):
    # These A3 fixtures project onto integer mm. Collapse coincident edges
    # and splits at model seams without bridging gaps between the shoulders.
    result=set()
    for a,b in lines:
        if not all(320<x<374 and 54<y<156 for x,y in (a,b)):
            continue
        raw=(*a,*b)
        require(all(abs(t-round(t))<.25 for t in raw),'side projection off grid')
        x,y,u,v=map(round,raw)
        require((x==u) != (y==v),'invalid side segment')
        if x==u:
            result.update(('v',x,i) for i in range(min(y,v),max(y,v)))
        else:
            result.update(('h',y,i) for i in range(min(x,u),max(x,u)))
    return result


def check_side(solid,hidden,mode,r):
    new=mode in ('partpanel','partwindow')
    x=345 if new else 332
    outline=[((x,y),(x+16,y)) for y in (55,155)]
    outline.extend(((u,55),(u,155)) for u in (x,x+16))
    require(side_edges(solid)==side_edges(outline),'side outline')
    expected=[]
    if new:
        rows=[81-2*r,81,129,129+2*r]
        rows.extend([79,91] if mode=='partwindow' else [99,111])
        if mode=='partpanel':
            for y in (85,125):
                rows.extend([y-6,y+6])
                for u in (351,355):
                    expected.append(((u,y-10),(u,y+10)))
                for v in (y-10,y+10):
                    expected.extend([((345,v),(351,v)),((355,v),(361,v))])
        expected.extend(((345,y),(361,y)) for y in rows)
    require(side_edges(hidden)==side_edges(expected),'side hidden edges')


def check_variant(pdf,mode,r,svg):
    items=words(pdf)
    check_gb_frame(items)
    if mode in ('partwindow','partpanel'):
        check_hidden(pdf,'holes')
    check_labels(items,r,mode in ('panel','partpanel'))
    subprocess.run(['pdftocairo','-svg',str(pdf),str(svg)],check=True)
    check_geometry(segments(svg),r)
    if mode in ('panel','partpanel'):
        check_panel_rims(svg)
        check_rear_leader(segments(svg))
    tree=ET.parse(svg)
    for path in tree.iterfind('.//{*}path'):
        if path.get('stroke-dasharray')!='3.6 1.8':
            path.attrib.pop('stroke-dasharray',None)
    hidden=segments(BytesIO(ET.tostring(tree.getroot())),dashed=True)
    check_side(segments(svg),hidden,mode,r)


def fetch(mode='window',archive=False):
    folder=Path(__file__).resolve().parents[1]/'reports'
    log=folder/f'{mode}.log'
    data=json.loads(log.read_text(encoding='utf-8-sig'))
    fixture=verify(data,mode)
    out=folder/mode/fixture
    if archive:
        run=data['runId']
        require(re.fullmatch('[0-9a-f]{32}',run),'run id')
        require(log.read_bytes()==(folder/'runs'/f'{mode}-{run}'/'output.log').read_bytes(),
                'archived run mismatch')
        with tempfile.TemporaryDirectory() as tmp:
            for r in (4,5):
                check_variant(out/f'window-R{r}.pdf',mode,r,Path(tmp)/'check.svg')
        print('PASS archive',mode,'R4/R5',out)
        return
    out.mkdir(parents=True,exist_ok=True)
    with tempfile.TemporaryDirectory(dir=out) as tmp:
        for r,name in [(4,'demo-复核/demo-复核.pdf'),(5,'window-R5.pdf')]:
            pdf=Path(tmp)/f'window-R{r}.pdf'
            source=f'{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}/{name}'
            subprocess.run(['scp','-q','-o','BatchMode=yes',source,str(pdf)],check=True)
            check_variant(pdf,mode,r,pdf.with_suffix('.svg'))
        for pdf in Path(tmp).glob('*.pdf'):
            pdf.replace(out/pdf.name)
    print('PASS',mode,'labels, geometry and linkage',out)


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('mode',nargs='?',default='window',choices=('window','partwindow','panel','partpanel'))
    parser.add_argument('--archive',action='store_true',help='Check local logs and PDFs without SSH')
    fetch(**vars(parser.parse_args()))
