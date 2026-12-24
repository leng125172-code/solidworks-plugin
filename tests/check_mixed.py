"""Verify the generated single-view combined-coordinate fixture."""
from collections import Counter
from itertools import combinations
import json
from pathlib import Path
import subprocess
import sys
from xml.etree import ElementTree as ET

from check_drawing import require
from check_overlap_pdf import overlap


def check_report(report):
    require(report['mode']=='mixed' and report['phase']=='done' and
            report['status']=='passed' and report['revision']=='29.5.1','session')
    for field in ('exitOk','exitRequested','closed','loaded','unloaded'):
        require(report[field] is True,field)
    for key in ('exitCode','remaining','loadCode','unloadCode'):
        require(type(report[key]) is int and report[key]==0,key)
    require(report['errorReport'] is False and report['observationSeconds']>=10,'monitor')
    t=report['trial']
    for field,expected in {'stage':'passed','protected':'8','existingX':'present',
                           'missingY':'created','clear':'True','count':'17','mismatch':'review','reviewed':'17','findings':'0',
                           'switched':'protected','closedDraft':'retained','beforeDatum':'unchanged','draftDimensions':'16','draftDiscard':'clean',
                           'existingOutput':'protected','draftPair':'saved','draftSource':'unchanged',
                           'draftReopen':'16','diameter3':'6','diameter5':'1','source':'unchanged'}.items():
        require(t[field]==expected,field)


def words(path):
    page,=ET.fromstring(subprocess.check_output(['pdftotext','-bbox',str(path),'-'])).findall('.//{*}page')
    return [(w.text,tuple(float(w.get(k))*25.4/72 for k in ('xMin','yMin','xMax','yMax')))
            for w in page.findall('.//{*}word')]


def check_pdf(path, with_holes=True, *, menu=True):
    labels=['0','20','25','30','35','40','45']
    items=words(path)
    selected=[(s,b) for s,b in items if s in labels+['80','50']]
    hole_notes=[]
    for text,bounds in items:
        if text!='贯穿':
            continue
        row=sorted((b[0],s) for s,b in items if abs(b[1]-bounds[1])<.25
                   and bounds[0]-30 < b[0] <= bounds[0])
        hole_notes.append(''.join(s for _,s in row))
    require(sorted(hole_notes)==(['5贯穿','6x3贯穿'] if with_holes else []),'hole quantity and diameter')
    require(Counter(s for s,_ in selected)==Counter(labels*2+['80']+(['50'] if menu else [])),'PDF labels')
    for (_,a),(_,b) in combinations(selected,2):
        require(min(overlap(a,b))<=0,'word overlap')
    # Use the two spatial clusters, not identical coordinate values, to
    # distinguish the two axes. In PDF space +Y points down.
    coords=[(s,b) for s,b in selected if s!='80']
    bottom=sorted(coords,key=lambda entry:entry[1][1],reverse=True)[:7]
    right=[entry for entry in coords if entry not in bottom]
    require([s for s,b in sorted(bottom,key=lambda e:e[1][0])]==labels,'X order')
    require([s for s,b in sorted(right,key=lambda e:-e[1][1])]==labels+(['50'] if menu else []),'Y order')
    require(max(b[0] for _,b in bottom)<min(b[0] for _,b in right),'axes')
    print('PASS: X and Y have independent ordered labels and the width is preserved')


def check_gb_frame(items):
    """A3 GB disposable fixture only. Position is in sheet mm from top left."""
    for field in ('材质','重量','比例','“图样名称”','“图样代号”'):
        hits=[b for s,b in items if s==field and b[0]>300 and b[1]>225]
        require(len(hits)==1,'missing or duplicate title field '+field)


if __name__=='__main__':
    check_report(json.loads(Path(sys.argv[1]).read_text(encoding='utf-8-sig')))
    check_pdf(Path(sys.argv[2]),menu=False)
    check_pdf(Path(sys.argv[3]), False)
