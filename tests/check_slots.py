"""Verify a disposable, native waist-slot run. Only fetch from its fixture ID."""
from pathlib import Path
import json
import math
import re
import subprocess
from offline_host import host_alias
import tempfile
from xml.etree import ElementTree as ET

from check_drawing import require
from check_mixed import words, check_gb_frame

def verify_missing(data):
    t=data['trial']
    require(data.get('probeCleanup') is True and data.get('monitorPids')==[]
            and data.get('reviewSourceOnly') is True,'missing dimension cleanup')
    require(re.fullmatch('[0-9a-f]{32}',t.get('fixtureId','')),'missing dimension fixture')
    for k,v in dict(stage='passed',beforeDatum='unchanged',draftDimensions='14',
                    deliveryBlocked='D01-middle',missingReview='D01-no-target',
                    draftDiscard='clean',draftSource='unchanged').items():
        require(t.get(k)==v,k)


def verify(data,mode='slots'):
    require(mode in ('slots','slotmix','dualslot','engslots','partslots','offsetslot','parallelslot','tripleslot','closeslot','engclose','slotguard','missingdim') and data['mode']==mode and data['revision']=='29.5.1' and
            data['phase']=='done' and data['status']=='passed','session')
    if mode=='engclose':
        require(data['trial'].get('entryPoint')=='SLDDRW','installed drawing')
        mode='closeslot'
    for field in ('exitOk','exitRequested','closed','loaded','unloaded'):
        require(data[field] is True,field)
    for key in ('exitCode','remaining','loadCode','unloadCode'):
        require(type(data[key]) is int and data[key]==0,key)
    require(data['errorReport'] is False and data['observationSeconds']>=10,'monitor')
    trial=data['trial']
    if mode=='missingdim':
        from check_mixed import check_shutdown
        check_shutdown(data)
        verify_missing(data)
        return None
    if mode=='slotguard':
        require(data.get('probeCleanup') is True and data.get('eventCheck')=='clear' and
                data.get('monitorPids')==[] and data.get('remainingPids')==[],'guard cleanup')
        for k,v in dict(stage='passed',blocked='S17',existing='S16-unchanged',reviewTargets='2',noExport='true').items():
            require(trial.get(k)==v,k)
        return None
    require(re.fullmatch('[0-9a-f]{32}',trial['fixtureId']),'fixture')
    expected=dict(stage='passed',beforeDatum='unchanged',draftDimensions='8',
            existingOutput='protected',draftPair='saved',draftSource='unchanged',
            draftReopen='8',slotRepeat='unchanged',sheetCount='9',sideThicknessMm='8',
            isoDimensions='0',positions='preserved',isoInitial='1',isoReopened='1',
            draftDiscard='clean',axis0='0,28,52,80',axis1='0,25')
    if mode=='slotmix':
        del expected['draftDiscard']
        expected.update(draftDimensions='11',draftReopen='11',sheetCount='12',axis0='0,15,40,65',
                        axis1='0,15,35,50',slotHoles='2X<MOD-DIAM>6THRU',leaderX='15',linkedSlot='10->12')
    if mode in ('dualslot','engslots','partslots','offsetslot','parallelslot','tripleslot','closeslot'):
        expected.update(draftDimensions='12',draftReopen='12',sheetCount='13',axis0='0,15,27,40',
                        axis1='0,15,35,50',slotHoles='2X<MOD-DIAM>6THRU',leaderX='15',
                        linkedSlot='10->12',fixedHorizontal='10',slotCount='2')
    if mode in ('parallelslot','tripleslot','closeslot'):
        expected['fixedLeft']=expected.pop('fixedHorizontal')
    if mode in ('offsetslot','parallelslot','tripleslot','closeslot'):
        expected.update(axis0='0,15,27,55')
        require(sorted(trial.get('offsetModel','').split('|'))==
                ['15.000,-10.000']*2+['15.000,10.000']*2,'offset model centers')
    if mode in ('tripleslot','closeslot'):
        expected.update(axis0='0,15,27,55,70' if mode=='closeslot' else '0,15,27,55,73',draftDimensions='14',draftReopen='14',sheetCount='15',fixedRight='8',slotCount='3')
    if mode in ('partslots','engslots'):
        expected.update(entryPoint='SLDPRT',slotSource='unchanged',sheetMm='420x297',
                        holeScales='2/2/0.8',styleHeights='4',styleDimensions='13')
        require(data.get('probeCleanup') is True and data.get('eventCheck')=='clear' and
                data.get('remainingPids')==[] and data.get('monitorPids')==[],'cleanup')
    for key,value in expected.items():
        require(trial[key]==value,key)
    return trial['fixtureId']

def check_labels(items,mixed=False,width=10,dual=False,offset=False,parallel=False,triple=False,close=False):
    def region(x0,x1,y0,y1):
        return [(s,x,y) for s,(x,y,_,_) in items if x0<x<x1 and y0<y<y1]
    require([s for s,x,y in sorted(region(78,260,174,205),key=lambda v:v[1])]==(['0','15','27','55','70' if close else '73'] if triple else ['0','15','27','55' if offset else '40'] if dual else ['0','15','40','65'] if mixed else ['0','28','52','80']),'X centres')
    require([s for s,x,y in sorted(region(266 if mixed else 65,293 if mixed else 83,48,165),key=lambda v:-v[2])]==(['0','15','35','50'] if mixed else ['0','25']),'Y centres')
    if mixed:
        require([s for s,x,y in region(150,182,15,38)]==['80'],'original width')
    else:
        require([s for s,x,y in region(293,310,90,120)]==['50'],'original height')
    require([s for s,x,y in region(322,356,14,55)]==['8'],'thickness')
    if mixed:
        def row(area):
            return ''.join(s for s,x,y in sorted(area,key=lambda v:v[1])).replace(' ','')
        if parallel:
            require(row(region(116,162,39,54))=='10贯穿','left slot width')
            require(row(region(182,215,33 if close else 39,54))==str(width)+'贯穿','adjustable slot width')
            if triple:
                require(row(region(215,254,33 if close else 39,54))=='8贯穿','right slot width')
            require(row(region(20,79,60,149))=='2x6贯穿','parallel paired holes')
            return
        if dual:
            shift=30 if offset else 0
            require(row(region(143+shift,190+shift,39,54))==str(width)+'贯穿','vertical width')
            require(''.join(s for s,x,y in sorted(region(48,74,108,144),key=lambda v:-v[2]))=='10贯穿','fixed width')
            require(row(region(20,79,60,108))=='2x6贯穿','dual paired hole')
            return
        require(row(region(143,190,39,54))==str(width)+'贯穿','slot width')
        note=row(region(20,79,70,155))
        require(note=='2x6贯穿','paired hole')
        return
    require(''.join(s for s,x,y in sorted(region(46,65,70,140),key=lambda v:-v[2]))=='10贯穿','slot width')

def segments(svg, *, dashed=False):
    for path in ET.parse(svg).iterfind('.//{*}path'):
        matrix=re.fullmatch(r'matrix[(]([^)]*)[)]',path.get('transform',''))
        if not matrix or path.get('stroke','none')=='none' or bool(path.get('stroke-dasharray'))!=dashed:
            continue
        a,b,c,d,tx,ty=map(float,matrix[1].replace(',',' ').split())
        prev=None
        for cmd,i,j in re.findall(r'([ML]) ([-+0-9.eE]+) ([-+0-9.eE]+)',path.get('d','')):
            x,y=float(i),float(j)
            point=((a*x+c*y+tx)*25.4/72,(b*x+d*y+ty)*25.4/72)
            if cmd=='L' and prev is not None:
                yield sorted([prev,point])
            prev=point


def check_slot_clearance(lines):
    # Dedicated horizontal width rail at X=62, with the outward arrow above
    # Y=115. The callout approaches from the left, then slopes up to its hole.
    lines=list(lines)
    rail=[min(a[1],b[1]) for a,b in lines if abs(a[0]-62)<.25 and abs(b[0]-62)<.25
          and abs(max(a[1],b[1])-115)<.2 and min(a[1],b[1])<112]
    shelf=[b for a,b in lines if 20<a[0]<55 and 55<b[0]<74 and
           abs(a[1]-b[1])<.1 and 60<a[1]<114 and b[0]-a[0]>15]
    # Require the inclined segment to start at the shelf and run upward
    # to the left hole. Its lower endpoint bounds the full segment in Y.
    leaders=[(a,b) for a,b in lines if 55<a[0]<74 and 60<a[1]<114 and
             105<b[0]<123 and 77<b[1]<96 and a[1]-b[1]>10]
    require(len(rail)==len(shelf)==len(leaders)==1,'missing or ambiguous slot leader')
    start,end=leaders[0]
    require(max(abs(x-y) for x,y in zip(start,shelf[0]))<.1,'disconnected slot leader')
    gap=rail[0]-max(shelf[0][1],start[1])
    require(gap>.75,
            'hole shelf or elbow too close to slot dimension')
    return gap


def check_parallel_side(dashed,width,triple=False):
    # The two slots share a pair of silhouettes before the right slot widens.
    # Keep the original pair after widening and require the extra two edges.
    ys=sorted((a[1]+b[1])/2 for a,b in dashed if abs(a[0]-332)<.3 and
              abs(b[0]-348)<.3 and abs(a[1]-b[1])<.1 and 55<a[1]<155)
    expected={79,91,119,131,75,135,85,125,85-width,125+width}
    if triple:
        expected.update((77,133))
    require(all(any(abs(y-t)<.25 for y in ys) for t in expected) and
            all(any(abs(y-t)<.25 for t in expected) for y in ys),'parallel side hidden edges')


def check_overall_clearance(lines,items):
    baselines=[y for (x,y),(u,v) in lines if abs(y-v)<.1 and abs(y-34)<.3
               and abs(min(x,u)-86)<.3 and abs(max(x,u)-246)<.3]
    require(len(baselines)==1,'overall dimension line')
    raised=[y for _,(x,y,_,_) in items if 182<x<250 and 32<y<38]
    require(len(raised)==2,'raised width text')
    gap=min(raised)-baselines[0]
    require(gap>.75,'raised text too close to overall dimension')
    return gap


def check_width_spacing(lines,width,close=False):
    # Identify each width line by its rail endpoints, then attach both stubs.
    row=[(min(x,u),max(x,u),y) for (x,y),(u,v) in lines
         if 34<y<51 and abs(v-y)<.1 and 110<x<260 and 110<u<260]
    require(len(row)==9,'width dimension line count')
    spans=[]
    for left,right in ((130,150),(196-width,196+width),(218,234) if close else (224,240)):
        main=[s for s in row if abs(s[0]-left)<.25 and abs(s[1]-right)<.25]
        require(len(main)==1,'width line attachment')
        y=main[0][2]
        first=[s for s in row if abs(s[1]-left)<.25 and abs(s[2]-y)<.1]
        last=[s for s in row if abs(s[0]-right)<.25 and abs(s[2]-y)<.1]
        require(len(first)==len(last)==1,'width line stubs')
        for part in (main[0],first[0],last[0]):
            row.remove(part)
        spans.append((first[0][0],last[0][1],y))
    require(abs(spans[0][2]-45)<.25,'unrelated width moved')
    if close:
        rows=sorted(s[2] for s in spans[1:])
        require(abs(rows[0]-39.5)<.25 and abs(rows[1]-45)<.25,'staggered width lines')
    else:
        require(all(abs(y-45)<.25 for _,_,y in spans),'unnecessary staggering')
    gap=min(math.hypot(max(0,b[0]-a[1]),b[2]-a[2]) for a,b in zip(spans,spans[1:]))
    require(gap>.75,'width lines overlap')
    return gap


def check_geometry(lines,width,dual=False,offset=False,parallel=False,triple=False,close=False):
    # A3 front centre (166,105), 2:1. Both straight sides extend from Y=85 to 125.
    # Check the geometry independently of the displayed number and witness lines.
    lines=list(lines)
    if parallel:
        # Separate straight edges, ordered left to right on the 2:1 sheet.
        rails=sorted(x for (x,y),(u,v) in lines if abs(x-u)<.1 and
                     abs(min(y,v)-85)<.2 and abs(max(y,v)-125)<.2 and 90<x<248)
        targets=(130,150,196-width,196+width)+((218,234) if close else (224,240) if triple else ())
        require(len(rails)==len(targets) and all(abs(x-t)<.25 for x,t in
                zip(rails,targets)),'parallel slot geometry')
        # Two holes at X=15. The selected one has the lower Y in model space.
        tips=[b for a,b in lines if 50<a[0]<75 and 60<a[1]<150 and 104<b[0]<124]
        require(len(tips)==1 and abs(((tips[0][0]-116)**2+(tips[0][1]-125)**2)**.5-6)<.4,
                'parallel leader misses lower hole')
        return
    center=196 if offset else 166
    if dual:
        for y in (115,135):
            require(sum(abs(x1-116)<.2 and abs(x2-140)<.2 and abs(y1-y)<.2 and abs(y2-y)<.2
                        for (x1,y1),(x2,y2) in lines)==1,'fixed horizontal rails')
    rails=[]
    leaders=[]
    for (x1,y1),(x2,y2) in lines:
        if abs(x1-x2)<.1 and abs(min(y1,y2)-85)<.2 and abs(max(y1,y2)-125)<.2 and abs(x1-center)<17:
            rails.append(x1)
        if 55<x1<74 and (65<y1<114 and y1-y2>10 if dual else 112<y1<130 and y1-y2>10) and x2-x1>25:
            leaders.append((x2,y2))
    require(len(rails)==2 and all(abs(x-target)<.25 for x,target in
            zip(sorted(rails),(center-width,center+width))),'slot geometry')
    require(len(leaders)==1 and 105<leaders[0][0]<123 and 77<leaders[0][1]<96,
            'leader crosses slot or misses left hole')


def check_variant(pdf,mode,width):
    close=mode in ('closeslot','engclose')
    triple=close or mode=='tripleslot'
    parallel=triple or mode=='parallelslot'
    dual=close or mode in ('dualslot','engslots','partslots','offsetslot','parallelslot','tripleslot','closeslot')
    offset=parallel or mode=='offsetslot'
    with tempfile.TemporaryDirectory() as tmp:
        items=words(pdf)
        check_gb_frame(items)
        check_labels(items,mode!='slots',width,dual,offset,parallel,triple,close)
        if mode in ("partslots","engslots"):
            from check_views import check_hidden
            check_hidden(pdf,'holes')
        if mode!='slots':
            svg=Path(tmp)/'sheet.svg'
            subprocess.run(['pdftocairo','-svg',str(pdf),str(svg)],check=True)
            check_geometry(segments(svg),width,dual,offset,parallel,triple,close)
            if triple:
                print("Width line gap mm",round(check_width_spacing(segments(svg),width,close),2))
            if close:
                print("Overall clearance mm",round(check_overall_clearance(segments(svg),items),2))
            if parallel:
                check_parallel_side(segments(svg,dashed=True),width,triple)
            if dual and not parallel:
                print('Slot arrow to hole shelf vertical clearance mm',round(check_slot_clearance(segments(svg)),2))


if __name__=='__main__':
    folder=Path(__file__).resolve().parents[1]/'reports'
    import argparse
    parser=argparse.ArgumentParser()
    parser.add_argument('mode',choices=('slots','slotmix','dualslot','engslots','partslots','offsetslot','parallelslot','tripleslot','closeslot','engclose','slotguard','missingdim'),nargs='?',default='slots')
    mode=parser.parse_args().mode
    fixture=verify(json.loads((folder/(mode+'.log')).read_text(encoding='utf-8-sig')),mode)
    if mode=='missingdim':
        print('PASS missing dimension identified in both menus, no export')
        raise SystemExit(0)
    if mode=='slotguard':
        print('PASS slotguard blocked placement, localized conflict, unchanged dimensions and no export')
        raise SystemExit(0)
    variants=[('demo-复核/demo-复核.pdf',mode+'.pdf',10)]
    if mode!='slots':
        variants.append(('wider.pdf',mode+'-12.pdf',12))
    with tempfile.TemporaryDirectory(dir=folder) as tmp:
        for name,file,width in variants:
            pdf=Path(tmp)/file
            source=f'{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}/{name}'
            subprocess.run(['scp','-q','-o','BatchMode=yes',source,str(pdf)],check=True)
            check_variant(pdf,mode,width)
        for _,file,_ in variants:
            (Path(tmp)/file).replace(folder/file)
    print('PASS',mode,'native slot width, coordinates, protected original, repeat, reopen and exit')
