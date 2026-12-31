"""Verify native hole callouts, repeat execution and a shared-coordinate model change."""
import json
from hashlib import sha256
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


def check_restart(saved,loaded,*,titles=False,installed=False):
    from datetime import datetime
    prefix='title' if titles else 'profile'
    if installed:
        require(titles,'installed restart is for title fixtures')
        prefix='engtitle'
    for row,mode in ((saved,prefix+'save'),(loaded,prefix+'load')):
        require(row['mode']==mode and row['phase']=='done' and row['status']=='passed'
                and row['revision']=='29.5.1' and row['trial']['stage']=='passed','restart session')
        if titles:
            require(row['trial']['fixtureId']==row['profileId'],'title fixture')
        else:
            require(row['trial']['savedDefault']=='Restart-Test','profile session')
        for key in ('loaded','unloaded','closed','exitRequested','exitOk','probeCleanup'):
            require(row[key] is True,key)
        for key in ('exitCode','loadCode','unloadCode','remaining','beforeClose','monitorsBefore'):
            require(type(row[key]) is int and row[key]==0,key)
        require(row['eventCheck']=='clear' and row['errorReport'] is False and row['observationSeconds']>=10
                and row['monitorPids']==row['remainingPids']==[] and not row.get('faults')
                and 'timeout' not in row and 0<=row['monitorCorePercent']<50,'shutdown')
    for key,length in [('profileId',32),('profileHash',64),('probeHash',64)]:
        require(saved[key]==loaded[key] and re.fullmatch('[a-fA-F0-9]{%d}'%length,saved[key]),key)
    require(saved['runId']!=loaded['runId'] and saved['process']!=loaded['process']
            and datetime.fromisoformat(saved['finishedAt'])<datetime.fromisoformat(loaded['startedAt']),'restart order')


def check(report,mode='holes',*,installed_hash=None):
    require(mode in ('holes','engholes','engtitlesave','titlesave','frompart','largepart','precision','profileload','a4auto','a4part','engload') and report['mode']==mode and report['status']=='passed' and report['phase']=='done'
            and report['revision']=='29.5.1','session')
    if mode=='engload':
        from check_engineer import verify_product
        require(installed_hash is not None,'candidate hash required')
        verify_product(report,mode,installed_hash)
    else:
        require(report['unloaded'] is True and type(report['unloadCode']) is int and report['unloadCode']==0,'unload')
    for field in ('loaded','exitRequested','closed','exitOk'):
        require(report[field] is True,field)
    if mode!='engload':
        require(type(report['loadCode']) is int and report['loadCode']==0,'explicit load')
    for key in ('exitCode','remaining'):
        require(type(report[key]) is int and report[key]==0,key)
    require(report['errorReport'] is False and report['observationSeconds']>=10,'monitor')
    t=report['trial']
    expected={'stage':'passed','beforeDatum':'unchanged','draftDimensions':'18',
                      'existingOutput':'protected','draftPair':'saved','draftSource':'unchanged',
                      'draftReopen':'18','notesRerun':'unchanged',
                      'positions':'preserved','sheetCount':'19',
                      'sideThicknessMm':'8','isoInitial':'1','isoReopened':'1','isoDimensions':'0',
                      'holeScales':'2/2/0.8','sheetMm':'420x297'}
    if mode in ('frompart','engtitlesave'):
        expected.update(partCoordinateGuard='H21-discarded')
    if mode in ('engtitlesave','titlesave','frompart'):
        expected.update(titleReopened='linked',titleMissing='rejected',titleRefresh='both',
                        titleOverflow='both rejected',titleFiles='unchanged')
        for field,y,h,overflow in [('oldName',29,18,False),('oldCode',19.5,8,False),
                                   ('updatedName',29,18,False),('updatedCode',19.5,8,False),
                                   ('longName',29,18,True),('wideCode',19.5,8,True)]:
            left,bottom,_,right,top,_=map(float,t[field].split(','))
            require(all(math.isfinite(v) for v in (left,bottom,right,top))
                    and left<right and bottom<top,field)
            inside=361<=left and right<=409 and y<=bottom and top<=y+h
            require(inside!=overflow,field)
    if mode in ('precision','profileload'):
        expected.update(sideThicknessMm='8.125',fractionalText='8.125/30.125/30.375',roundedCount='3')
        require(re.fullmatch(r'8[.]1[23]/30[.]1[23]/30[.]3[78]',t['reducedText']),'reduced precision')
    if mode=='a4auto':
        expected.update(paperChoice='factory-A4',sheetMm='210x297',holeScales='1/1/0.8')
        require('savedDefault' not in t and report.get('closeMethod')=='SC_CLOSE' and
                report.get('beforeClose')==0 and report.get('detachedAt'),'automatic paper session')
    if mode in ('a4part','engload'):
        expected.update(savedDefault='GB-A4',sheetMm='210x297',holeScales='1/1/0.8')
    if mode=='largepart':
        expected.update(sideThicknessMm='32',holeScales='0.5/0.5/0.2')
    if mode in ('engtitlesave','titlesave','frompart','largepart','precision','profileload','a4auto','a4part','engload'):
        expected.update(entryPoint='SLDPRT',draftDiscard='clean',styleHeights='4',styleDimensions='19')
        require(report.get('probeCleanup') is True and report.get('eventCheck')=='clear' and
                report.get('remainingPids')==[] and report.get('monitorPids')==[],'cleanup')
    else:
        require(t.get('countReview')=='H10 7 readonly','reopened count menu')
        require(t.get('missingReviewAll')=='H42 7 readonly','all callouts removed menu')
        expected.update(reload='0',countChange='6->7 rejected',changedDrawing='unchanged')
    for key,value in expected.items():
        require(t.get(key)==value,key)
    require(re.fullmatch('[0-9a-f]{32}',t['fixtureId']),'fixture id')
    return t['fixtureId']


def check_outlines(lines,precise=False):
    # GB A3, top-left origin, mm. Require actual printed projections on paper.
    edges=list(lines)
    tolerance=.3
    for left,right in [(86,246),(344.875,361.125) if precise else (345,361)]:
        for x in (left,right):
            require(any(math.dist(a,(x,55))<tolerance and math.dist(b,(x,155))<tolerance
                        for a,b in edges),'missing 100 mm vertical contour')
        for y in (55,155):
            require(any(math.dist(a,(left,y))<tolerance and math.dist(b,(right,y))<tolerance
                        and (not precise or left<300 or abs(b[0]-a[0]-16.25)<.05)
                        for a,b in edges),"incorrect projected width")


def check_sheet(path, large=False, *, existing=False, precise=False, updated=False, default_part=False):
    check_pdf(path,factor=4 if large else 1,precise=precise)
    items=words(path)
    require([s for s,b in items if 323<b[0]<383 and 12<b[1]<55]==['8.125' if precise else '32' if large else '8'],'side thickness')
    require([s for s,b in items if 347<b[0]<360 and 258<b[1]<267]==['1:2' if large else '2:1'],'title scale')
    # GB fixture only. Poppler reports font boxes, not nominal CAD height.
    # Include each hole note once and measure rotated X text across its width.
    spans=[]
    for s,(x,y,u,v) in items:
        if not (25<x<380 and 22<y<210):
            continue
        if s=='贯穿' or (s.replace('.','',1).isdecimal() and x>75):
            spans.append(u-x if y>165 else v-y)
    expected=4.65 if precise else 4.46 if existing else 5.10
    if precise:
        fonts=subprocess.check_output(['pdffonts',str(path)],text=True)
        require(any(re.search(r'\bSimSun\s+CID TrueType\s+Identity-H\s+yes\b',line) for line in fonts.splitlines()),'SimSun font')
    require(len(spans)==19 and all(abs(span-expected)<.08 for span in spans),'PDF dimension text size')
    check_gb_frame(items,mapped=not precise and not large and not existing and not default_part,updated=updated)
    check_hidden(path,'holes')
    with tempfile.TemporaryDirectory() as folder:
        svg=Path(folder)/'sheet.svg'
        subprocess.run(['pdftocairo','-svg',str(path),str(svg)],check=True)
        check_outlines(segments(svg),precise)
        # Six diameter-3 bores plus the diameter-5 bore sharing the top row.
        # Both plates project to the same paper dimensions.
        edges=list(segments(svg,dashed=True))
        for y in [60,70]+[(94.25 if precise and c==95 else c)+d for c in range(65,116,10) for d in (-3,3)]:
            require(any(math.dist(a,(345,y))<.3 and math.dist(b,(361,y))<.3
                        for a,b in edges),f'missing side hidden edge at {y} mm')


def check_a4_edges(solid,dashed):
    # Sheet millimetres, top-left origin. Account for PDF vector rounding.
    def edge(lines,p,q):
        require(sum(math.dist(a,p)<.35 and math.dist(b,q)<.35 for a,b in lines)==1,f'A4 edge {p} {q}')
    for x,w in [(48.2,80),(179,8)]:
        for side in (x,x+w):
            edge(solid,(side,58.16),(side,108.16))
        for y in (58.16,108.16):
            edge(solid,(x,y),(x+w,y))
    for y in [60.66,65.66]+[63.16+5*i+d for i in range(6) for d in (-1.5,1.5)]:
        edge(dashed,(179,y),(187,y))


def check_a4(path):
    info=subprocess.check_output(['pdfinfo',path],text=True)
    require(re.search(r'Pages:\s+1\b',info) and re.search(r'Page size:\s+595[.]\d+ x 841[.]\d+ pts',info),'A4 portrait')
    check_pdf(path)
    items=words(path)
    require([s for s,b in items if 170<b[0]<195 and 20<b[1]<50]==['8'],'A4 thickness')
    require([s for s,b in items if 138<b[0]<150 and 260<b[1]<270]==['1:1'],'A4 title scale')
    for field in ('材质','比例','重量','“图样名称”','“图样代号”'):
        require(sum(s==field and 100<b[0]<200 and 231<b[1]<287 for s,b in items)==1,field)
    marks=[b for s,b in items if 10<b[0]<200 and 16<b[1]<153 and
           (s=='贯穿' or (b[0]>40 and s.isdecimal()))]
    require(len(marks)==19 and all(abs((u-x if y>130 else v-y)-5.10)<.08 for x,y,u,v in marks),'A4 dimension text')
    for axis,n in [(0,7),(1,8)]:
        boxes=sorted([b for b in marks if (b[1]>130 if axis==0 else 150<b[0]<168)],key=lambda b:b[axis])
        require(len(boxes)==n and all(b[axis]-a[axis+2]>=.75 for a,b in zip(boxes,boxes[1:])),'A4 ordinate gap')
    check_hidden(path,'a4part')
    with tempfile.TemporaryDirectory() as folder:
        svg=Path(folder)/'sheet.svg'
        subprocess.run(['pdftocairo','-svg',str(path),str(svg)],check=True)
        check_a4_edges(list(segments(svg)),list(segments(svg,dashed=True)))


if __name__=='__main__':
    import argparse
    parser=argparse.ArgumentParser()
    parser.add_argument('mode',choices=('holes','engholes','frompart','largepart','precision','profileload','a4auto','a4part','engload'),nargs='?',default='holes')
    mode=parser.parse_args().mode
    folder=Path(__file__).resolve().parents[1]/'reports'
    report=json.loads((folder/f'{mode}.log').read_text(encoding='utf-8-sig'))
    if mode=='profileload':
        check_restart(json.loads((folder/'profilesave.log').read_text(encoding='utf-8-sig')),report)
    digest=None
    if mode=='engload':
        from check_engineer import verify_restart
        saved=json.loads((folder/'engsave.log').read_bytes())
        digest=saved['engineerHash']
        verify_restart(saved,report,digest)
    fixture=check(report,mode,installed_hash=digest)
    with tempfile.TemporaryDirectory(dir=folder) as tmp:
        dest=Path(tmp)/'holes.pdf'
        source=f'{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}/demo-复核/demo-复核.pdf'
        subprocess.run(['scp','-q','-o','BatchMode=yes',source,str(dest)],check=True)
        if mode in ('a4auto','a4part','engload'):check_a4(dest)
        else:check_sheet(dest,mode=='largepart',existing=mode in ('holes','engholes'),precise=mode in ('precision','profileload'))
        if mode=='a4auto':
            uid=report['runId']
            require(re.fullmatch('[0-9a-f]{32}',uid),'run id')
            run=folder/'runs'/('a4auto-'+uid)
            raw=(run/'output.log').read_bytes()
            require(json.loads(raw)==report and raw==(folder/'a4auto.log').read_bytes(),'stale A4 run')
            pdf=dest.read_bytes()
            binding=json.dumps(dict(run=uid,fixture=fixture,log=sha256(raw).hexdigest(),
                pdf=sha256(pdf).hexdigest(),probe=report['probeHash']),sort_keys=True).encode()
            for name,content in [('a4auto.pdf',pdf),('a4auto.json',binding)]:
                target=run/name
                if target.exists():
                    require(target.read_bytes()==content,'changed native A4 evidence')
                else:
                    with target.open('xb') as output:
                        output.write(content)
        dest.replace(folder/f'{mode}.pdf')
    print('PASS',mode,'menu delivery, projections, hole groups and reopen')
