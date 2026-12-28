"""Verify the generated three-view combined-coordinate fixture."""
from collections import Counter
from itertools import combinations
import json
from datetime import datetime
from pathlib import Path
import subprocess
import sys
from xml.etree import ElementTree as ET

from check_drawing import require
from check_overlap_pdf import overlap


def check_shutdown(report, *, unloaded=True):
    require(not any(k in report for k in ('timeout','failedAt','closeError','releaseError')),'shutdown failure')
    require(report['loaded'] is unloaded and report['unloaded'] is unloaded,'plugin state')
    for field in ('exitOk','exitRequested','closed'):
        require(report[field] is True,field)
    host=report.get('mode')=='stepexit'
    require((report.get('hostUnload') is True and 'unloadCode' not in report) if host else
            'hostUnload' not in report,'unload path')
    codes=('loadCode',) if host else ('loadCode','unloadCode') if unloaded else ()
    for key in ('exitCode','remaining')+codes:
        require(type(report[key]) is int and report[key]==0,key)
    require(report['errorReport'] is False and report['observationSeconds']>=10,'monitor')
    require(report.get('eventCheck')=='clear' and not report.get('faults'),'CAD event log')
    require(report.get('remainingPids')==[], 'residual CAD processes')
    for key in ('beforeUnload','beforeClose'):
        require(type(report.get(key)) is int and report[key]==0,key)
    stages=['startedAt','trialEnded','detachedAt','closeRequestedAt','observedAt','finishedAt']
    if unloaded:
        stages.insert(4 if host else 2,'unloadedAt')
    stamps=[datetime.fromisoformat(report.get(k,'')) for k in stages]
    require(all(t.tzinfo for t in stamps) and stamps==sorted(stamps),'shutdown order')
    require((stamps[-1]-stamps[-2]).total_seconds()>=9.99,'exit observation interval')


def check_report(report,mode='mixed'):
    require(mode in ('mixed','draftonly') and report['mode']==mode and report['phase']=='done' and
            report['status']=='passed' and report['revision']=='29.5.1','session')
    check_shutdown(report)
    t=report['trial']
    expected=dict(stage='passed',seedX='created',switched='protected',closedDraft='retained',
                  beforeDatum='unchanged',draftDimensions='16',draftDiscard='clean',
                  coordinateGuard='H21',delivery='absent',draftSource='unchanged',
                  coordinateViews='16+1+0',holeScales='2/2/0.8',sideHidden='1',isoInitial='1')
    require(not {'existingOutput','draftPair','draftReopen'}.intersection(t),'unexpected delivery')
    if mode=='mixed':
        expected.update(protected='8',existingX='present',missingY='created',clear='True',count='18',combinedViews='preserved',
                        mismatch='review',reviewed='19',findings='0',diameter3='6',diameter5='1',source='unchanged')
    else:
        expected.update(sideGuard='V17',sideSource='unchanged',sideDelivery='no-copy-or-export')
        require('existingX' not in t and 'count' not in t,'additional file operations')
    for field,value in expected.items():
        require(t.get(field)==value,field)


def words(path):
    page,=ET.fromstring(subprocess.check_output(['pdftotext','-bbox',str(path),'-'])).findall('.//{*}page')
    return [(w.text,tuple(float(w.get(k))*25.4/72 for k in ('xMin','yMin','xMax','yMax')))
            for w in page.findall('.//{*}word')]


def check_pdf(path, with_holes=True, *, menu=True, factor=1, precise=False):
    labels=[str(n*factor) for n in (0,20,25,30,35,40,45)]
    xlabels,ylabels=labels.copy(),labels.copy()
    if precise:
        xlabels[3],ylabels[3]='30.125','30.375'
    width,height=str(80*factor),str(50*factor)
    items=words(path)
    selected=[(s,b) for s,b in items if s in labels+xlabels+ylabels+[width,height]]
    hole_notes=[]
    for text,bounds in items:
        if text!='贯穿':
            continue
        row=sorted((b[0],s) for s,b in items if abs(b[1]-bounds[1])<.25
                   and bounds[0]-30 < b[0] <= bounds[0])
        hole_notes.append(''.join(s for _,s in row))
    require(sorted(hole_notes)==(sorted([f'{5*factor}贯穿',f'6x{3*factor}贯穿']) if with_holes else []),'hole quantity and diameter')
    require(Counter(s for s,_ in selected)==Counter(xlabels+ylabels+[width]+([height] if menu else [])),'PDF labels')
    for (_,a),(_,b) in combinations(selected,2):
        require(min(overlap(a,b))<=0,'word overlap')
    # Use the two spatial clusters, not identical coordinate values, to
    # distinguish the two axes. In PDF space +Y points down.
    coords=[(s,b) for s,b in selected if s!=width]
    bottom=sorted(coords,key=lambda entry:entry[1][1],reverse=True)[:7]
    right=[entry for entry in coords if entry not in bottom]
    require([s for s,b in sorted(bottom,key=lambda e:e[1][0])]==xlabels,'X order')
    require([s for s,b in sorted(right,key=lambda e:-e[1][1])]==ylabels+([height] if menu else []),'Y order')
    require(max(b[0] for _,b in bottom)<min(b[0] for _,b in right),'axes')
    print('PASS: X and Y have independent ordered labels and the width is preserved')


def check_gb_frame(items, *, mapped=False, updated=False):
    """A3 GB disposable fixture only. Position is in sheet mm from top left."""
    placeholders=('“图样名称”','“图样代号”')
    if mapped:
        old,new=('孔板','PL-008'),('安装底板','PL-009')
        name,code=new if updated else old
        stale=old if updated else new
        require(not any(s in (*placeholders,*stale,'BASE') for s,b in items),'stale title field')
        for value,top,bottom in [(name,249,269),(code,269,278)]:
            hits=[b for s,b in items if s==value]
            require(len(hits)==1,'missing or duplicate '+value)
            x,y,u,v=hits[0]
            require(360<x<u<410 and top<y<v<bottom,'wrong title cell '+value)
    for field in ('材质','重量','比例')+(() if mapped else placeholders):
        hits=[b for s,b in items if s==field and b[0]>300 and b[1]>225]
        require(len(hits)==1,'missing or duplicate title field '+field)


if __name__=='__main__':
    check_report(json.loads(Path(sys.argv[1]).read_text(encoding='utf-8-sig')))
    from check_holes import check_sheet
    check_sheet(Path(sys.argv[2]),existing=True)
