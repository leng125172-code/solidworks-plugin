"""Multi-view and counterbore checks for isolated fixtures only."""
from collections import Counter
from pathlib import Path
import json
import math
import re
import subprocess
from offline_host import host_alias
import sys
import tempfile
from xml.etree import ElementTree as ET
from check_drawing import require
from check_mixed import words, check_pdf, check_shutdown, check_gb_frame

CONTROLS = ('stepcontrol','stepload','stepcancel','stepcopy')
PREVIEWS = ('stepcoords','stepnotes','stepdrain','steppending','steppreview')
STEP_MODES = PREVIEWS+('stepreopen','stepexit','stepped')


def verify(data,mode):
    require(mode in ('views','bores','engstepped')+STEP_MODES+CONTROLS and data['mode']==mode and data['phase']=='done'
            and data['revision']=='29.5.1' and data['status']=='passed','run')
    if mode=='engstepped':
        require(data['trial'].get('entryPoint')=='SLDDRW','installed drawing')
        mode='stepped'
    external=mode=='stepcontrol'
    require(data['loaded'] is (not external) and data['unloaded'] is (not external),'load state')
    if external:
        require(data.get('controlNoCallbacks') is True and not
                {'entry','loadCode','unloadCode','unloadedAt','preloaded'}.intersection(data),'external only')
    for field in ('exitRequested','closed','exitOk'):
        require(data[field] is True,field)
    for key in ('exitCode','remaining')+(() if external or mode=='stepexit' else ('loadCode','unloadCode')):
        require(type(data.get(key)) is int and data[key]==0,key)
    require(data['errorReport'] is False and data['observationSeconds']>=10,'monitor')
    t=data['trial']
    require(t['stage']=='passed' and re.fullmatch('[0-9a-f]{32}',t['fixtureId']),'fixture')
    if mode in STEP_MODES+CONTROLS+('bores',):
        check_shutdown(data,unloaded=not external)
    iso='previewIso' if mode in PREVIEWS else 'isoReopened'
    require(t['isoInitial']=='1' and (mode in CONTROLS or t.get(iso)=='1'),'hidden lines mode')
    if mode=='views':
        for key,value in {'beforeDatum':'unchanged','draftDimensions':'18',
                          'existingOutput':'protected','draftPair':'saved','draftSource':'unchanged',
                          'draftReopen':'18','notesRerun':'unchanged','sheetCount':'19',
                          'sideThicknessMm':'8','isoDimensions':'0','positions':'preserved'}.items():
            require(t[key]==value,key)
    else:
        require(t['classified'].split(';')==[
            '-27,13,Counterbore,Front,4,8,3','-10,13,Counterbore,Front,4,8,3',
            '10,13,Counterbore,Rear,4,8,3','27,13,Counterbore,Front,4,8,4',
            '-27,-13,Counterbore,Front,4,10,3','-10,-13,Through,Both,4,0,0',
            '10,-13,Blind,Front,4,0,3'],'bore geometry')
        if mode in CONTROLS:
            require(('copyOnly' in t)==(mode=='stepcopy'),'copy scope')
            if mode=='stepcopy':
                require(t['copyOnly']=='opened unchanged and removed' and t.get('beforeDatum')=='unchanged'
                        and 'seedOnly' not in t and 'cancelOnly' not in t,'copy only')
            elif mode=='stepcancel':
                require(t.get('cancelOnly')=='no copy or export' and t.get('beforeDatum')=='unchanged'
                        and 'seedOnly' not in t,'cancel before datum')
            else:
                require(t.get('seedOnly')=='three views, no command' and 'beforeDatum' not in t
                        and 'cancelOnly' not in t,'no menu command')
            require(t.get('protected')=='2'
                    and t.get('sheetMm')=='420x297' and t.get('reload')=='0','seed control')
            require(not any(k.startswith(('draft','note','axis')) or k in
                        ('delivery','updatedThicknessMm','previewIso','isoReopened') for k in t),
                    'unexpected menu work')
            return t['fixtureId']
        pilot='<MOD-DIAM>4THRU'
        step=pilot+'<HOLE-SPOT><MOD-DIAM>'
        if mode=='stepcoords':
            require(t.get('note0')==pilot and {k for k in t if k.startswith('note')}=={'note0'},
                    'only existing through callout')
        else:
            require({k for k in t if re.fullmatch(r'note[0-9]+',k)}==
                    {'note'+str(i) for i in range(6)},'exact callout count')
            require(Counter(t.get('note'+str(i)) for i in range(6))==Counter([
                '2X'+step+'8<HOLE-DEPTH>3',pilot+'REAR<HOLE-SPOT><MOD-DIAM>8<HOLE-DEPTH>3',
                step+'8<HOLE-DEPTH>4',step+'10<HOLE-DEPTH>3',pilot,
                '<MOD-DIAM>4<HOLE-DEPTH>3']),'native callout text')
        if mode in STEP_MODES:
            expected=dict(beforeDatum='unchanged',protected='2',draftDimensions='16',draftSource='unchanged',
                          notesRerun='unchanged',sheetCount='17',sideThicknessMm='8',isoDimensions='0',
                          positions='preserved',rearHidden='1',axis0='0,13,30,50,67',axis1='0,12,38,50')
            if mode=='stepcoords':
                expected.update(draftDimensions='11',sheetCount='12')
                del expected['notesRerun']
            for field,required in [
                ('livePreviewProxies',mode in ('stepdrain','steppreview','stepreopen','stepexit','stepped')),
                ('liveReopenProxies',mode in ('stepreopen','stepexit','stepped')),
                ('liveThicknessProxies',mode in ('stepexit','stepped'))]:
                require((field in t)==required and (not required or t[field]=='0'),field)
            if mode in ("stepnotes","stepdrain","steppending"):
                expected["notesRerun"]="skipped"
            if mode in PREVIEWS:
                expected['delivery']='absent'
                if mode=='steppending':
                    require(data.get('pendingPreserved') is True and 'draftDiscard' not in t,'pending copy')
                    expected['closedDraft']='retained'
                else:
                    require('pendingPreserved' not in data and 'closedDraft' not in t,'unexpected retention')
                    expected['draftDiscard']='clean'
                require(not {'draftPair','draftReopen','isoReopened','existingOutput'}.intersection(t),'early delivery')
            else:
                expected.update(existingOutput='protected',draftPair='saved',draftReopen='16')
            if mode in ('stepexit','stepped'):
                expected.update(printScales='2,2,0.8',updatedThicknessMm='12',thicknessReread='17 clean')
            else:
                require(not {'updatedThicknessMm','thicknessReread','printScales'}.intersection(t),'unexpected thickness change')
            for key,value in expected.items():
                require(t.get(key)==value,key)
        else:
            for key,value in dict(isoConflict='located',sideLine='located',neighborNoRoom='restored',
                                  sideConflict='resolved',axialStep='12/8/4@1/4/8',
                                  axialCone='8/4@90',axialGuard='H25x2').items():
                require(t.get(key)==value,key)
            require(t.get('neighborMoveMm')=='18','expected nearby placement')
            require(t['issues']=='0' and t['reopened']=='6+1+0' and t['changedPair']=='4->5','reopen')
    return t['fixtureId']


def rim_lengths(svg,enlarged=False,rings=None,changed=False):
    ox,oy,scale=(166,192,2) if enlarged else (134.4,166.32,1)
    # Known A3, front view 1:1. Transform each line segment into sheet mm.
    # A dashed path describes the full underlying arc, including its gaps.
    if rings is None:
        pilot=2.5 if changed else 2
        rings=[(-27,13,4),(-10,13,4),(10,13,4),(27,13,4),(-27,-13,5),
           (-27,13,pilot),(-10,13,pilot),(10,13,2),(27,13,2),(-27,-13,2)]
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
            pt=(((a*x+c*y+tx)*25.4/72-ox)/scale,(297-(b*x+d*y+ty)*25.4/72-oy)/scale)
            if op=='L' and prev and abs(pt[0])<36 and abs(pt[1])<21:
                for key in rings:
                    cx,cy,r=key
                    if all(abs(math.dist(q,(cx,cy))-r)<.18 for q in (prev,pt,((prev[0]+pt[0])/2,(prev[1]+pt[1])/2))):
                        length[key][style]+=math.dist(prev,pt)
            prev=pt
    return length


def check_rims(svg,enlarged=False,changed=False):
    length=rim_lengths(svg,enlarged,changed=changed)
    for key,styles in length.items():
        style='hidden' if key==(10,13,4) else 'visible'
        other='visible' if style=='hidden' else 'hidden'
        circumference=2*math.pi*key[2]
        require(.93*circumference<=styles[style]<=1.07*circumference and
                styles[other]<.04*circumference,f'{key} expected {style}, got {styles}')
    print('PASS: four solid front outer rims, one hidden rear outer rim, five solid inner rims')


def iso_clearance(limits):
    # Measured template limits for this one GB fixture in sheet mm.
    require(limits and min(limits)>=69 and max(limits)<=139,'iso enters title block or side view')
    require(59<max(limits)-min(limits)<66,'iso printed size')
    return min(limits)-66,142-max(limits)


def check_hidden(path,mode):
    # Poppler's vector export for these A3 fixtures. Restrict to the ISO
    # envelope so dash-dot centrelines elsewhere cannot satisfy this test.
    x,y=(268.8,92.07) if mode=='views' else (284.4,98.32)
    if mode in ('stepped','holes','a4part'):
        x,y=(136.5,104) if mode=='a4part' else (353,104)
    with tempfile.TemporaryDirectory() as folder:
        svg=Path(folder)/'sheet.svg'
        subprocess.run(['pdftocairo','-svg',str(path),str(svg)],check=True)
        if mode in ('bores','bores5','stepped'):
            check_rims(svg,mode=='stepped',mode=='bores5')
        counts=Counter()
        limits=[]
        for p in ET.parse(svg).iterfind('.//{*}path'):
            m=re.fullmatch(r'matrix[(]([^)]*)[)]',p.get('transform',''))
            if not m:
                continue
            a,b,c,d,tx,ty=map(float,m[1].replace(',',' ').split())
            if mode in ('stepped','holes','a4part'):
                if abs(tx*25.4/72-x)>34 or abs(297-ty*25.4/72-y)>44:
                    continue
                path=[((a*float(i)+c*float(j)+tx)*25.4/72,297-(b*float(i)+d*float(j)+ty)*25.4/72)
                      for i,j in re.findall(r'[ML] ([-+0-9.eE]+) ([-+0-9.eE]+)',p.get('d',''))]
                if not path or any(abs(px-x)>34 or abs(py-y)>44 for px,py in path):
                    continue  # exclude page-spanning frame and side-view paths
                limits.extend(py for px,py in path)
            elif abs(tx*25.4/72-x)>19 or abs(297-ty*25.4/72-y)>21:
                continue
            dash=p.get('stroke-dasharray','').split()
            if not dash:
                counts['solidSegments']+=p.get('d','').count(' L ')
            elif len(dash)==2:
                counts['dashed']+=1
                if p.get('d','').count(' L ')>4:
                    counts['curved']+=1
        if mode in ('stepped','holes','a4part'):
            print('ISO clearance mm',*(round(gap,2) for gap in iso_clearance(limits)))
        print(mode,dict(counts))
        require(counts['solidSegments']>=4 and counts['dashed']>=3 and counts['curved']>=1,'iso hidden edges')


def fetch(mode):
    folder=Path(__file__).resolve().parents[1]/'reports'
    if mode in ('bores','bores-history'):
        from bore_archive import capture
        return capture(folder,json.loads((folder/'bores.log').read_text(encoding='utf-8-sig')),mode=='bores-history')
    fixture=verify(json.loads((folder/(mode+'.log')).read_text(encoding='utf-8-sig')),mode)
    prefix=mode
    if mode=='engstepped':
        mode='stepped'
    if mode in CONTROLS:
        print('PASS',mode,'seven-hole plate creation and shutdown without preview')
        return
    if mode in PREVIEWS:
        print('PASS',mode,'preview without export and shutdown')
        return
    name='demo-复核/demo-复核.pdf'
    variants=[(name,prefix+'.pdf','8')]
    if mode in ('stepexit','stepped'):
        variants.append(('thicker.pdf',prefix+'-12mm.pdf','12'))
    with tempfile.TemporaryDirectory(dir=folder) as tmp:
        for name,file,thickness in variants:
            dest=Path(tmp)/file
            source=f'{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}/{name}'
            subprocess.run(['scp','-q','-o','BatchMode=yes',source,str(dest)],check=True)
            check_sheet(dest,'stepped' if mode in ('stepreopen','stepexit') else mode,thickness)
            if mode in STEP_MODES:
                check_gb_frame(words(dest))
        for _,file,_ in variants:
            (Path(tmp)/file).replace(folder/file)
    print('PASS',prefix,'sheet, thickness and native dimensions')


def check_neighbor(items,hit):
    # Synthetic GB A3 only. Side projection 284.4 +/- 4, 166.32 +/- 25 mm.
    # PDF boxes are measured from the top left. Locate the blind hole 4 and 3.
    labels=[(s,b) for s,b in items if 235<b[0]<350 and 95<b[1]<170]
    require(Counter(s for s,b in labels)==Counter(['4','3']),'blind hole labels')
    require(abs(labels[0][1][1]-labels[1][1][1])<.2,'blind hole row')
    depths=[]
    for _,(x,y,r,b) in labels:
        require(0<x<r<420 and 0<y<b<297,'valid blind hole box')
        depths.append(min(min(288.4,r)-max(280.4,x),min(155.68,b)-max(105.68,y)))
    require(max(depths)>0 if hit else max(depths)<=-.5,'side interference')
    print('side projection signed overlaps mm',*[round(v,3) for v in depths])


def check_sheet(dest,mode,thickness):
    if mode=='views':
        from check_holes import check_sheet as check_plate
        return check_plate(dest,existing=True)
    check_hidden(dest,mode)
    items=words(dest)
    sx,sy=(353,35) if mode=='stepped' else (280,85)
    require([text for text,b in items if abs(b[0]-sx)<30 and abs(b[1]-sy)<30]==[thickness],'side thickness')
    require(sum('反面' in text for text,b in items)==1,'rear marking')
    if mode=='stepped':
        bottom=sorted((b[0],s) for s,b in items if 80<b[0]<230 and 174<b[1]<204)
        right=sorted((-b[1],s) for s,b in items if 272<b[0]<285 and 48<b[1]<159)
        require([s for _,s in bottom]==['0','13','30','50','67'],'projected X')
        require([s for _,s in right]==['0','12','38','50'],'projected Y')
        require(sum(s=='80' for s,b in items if 145<b[0]<181)==1,'existing width')


if __name__=='__main__':
    fetch(sys.argv[1])
