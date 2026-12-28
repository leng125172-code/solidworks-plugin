"""Offline B01–B10 pair check. Compare printed labels to the reopened CAD drawing."""
from collections import Counter
from hashlib import sha256
from decimal import Decimal
from itertools import combinations
from math import hypot, isfinite
from pathlib import Path
import re
import subprocess
import tempfile
from xml.etree import ElementTree as ET

from check_drawing import require
from check_mixed import check_gb_frame
from check_overlap_pdf import overlap
from offline_host import host_alias

# This is a positional tolerance for Poppler font boxes vs CAD anchors, in
# sheet mm. Nominal dimensions are compared as strings, never with this margin.
CENTER_MM = 2.0
COUNTS = dict(M=35, B=12, S=3, A1=2, A2=2, A3=3, A4=3)
DEPTHS = {'A1':['6','(10)'], 'A2':['7','(9)'], 'A3':['4','5','(11)'], 'A4':['5','6','(5)']}
# Independent of the re-opened model and the PDF. The inclined-slot end
# coordinate is derived from 75 - 12 cos(30°), unlike a nominal design input.
BASE = {
    'M': [150,160,10,10,10,8,10,10,22,36,16,12,24,24,33,22,24,24,22,
          '30°','4-R4贯穿',0,13,25,57,63,114,0,14,49,60,89,94,140],
    'B': [10,10,8,24,24,24,0,13,113,0,60,100],
    'S': [16,8,'60°'],
}
FILES = {'pdf':'layeredPdfSha256', 'SLDDRW':'layeredDrawingSha256'}


def anchors(trial):
    for key in FILES.values():
        digest=trial.get(key)
        require(isinstance(digest,str) and re.fullmatch('[a-f0-9]{64}',digest) and int(digest,16),key)
    require(len({trial[k] for k in FILES.values()})==2,'identical pair digests')
    rows=trial.get('layeredText','').split('|')
    require(len(rows)==sum(COUNTS.values()),'layeredText count')
    result=[]
    for row in rows:
        fields=row.split(',')
        require(len(fields)==4,'layeredText row')
        view,x,y,text=fields
        require(view in COUNTS and re.fullmatch(r'(?:[0-9]+(?:\.[0-9]+)?°?|\([0-9]+(?:\.[0-9]+)?\)|4-R4贯穿)',text),
                'unexpected dimension '+row)
        x,y=float(x),float(y)
        require(10<x<410 and 10<y<287 and not (x>=230 and y<=66),'anchor outside usable sheet')
        result.append((view,x,y,text))
    require(Counter(v for v,*_ in result)==COUNTS and len({(x,y) for _,x,y,_ in result})==len(rows),
            'unexpected view counts or duplicate anchors')
    def canonical(label):
        return re.sub(r'\.0+(?=°?\)?$)', '', label)
    for view,expected in {**BASE,**DEPTHS}.items():
        actual=Counter(canonical(s) for v,_,_,s in result if v==view)
        actual.subtract(map(str,expected))
        if view=='M':
            extra=list(actual.elements())
            require(len(extra)==1 and re.fullmatch(r'64\.[0-9]{2,12}',extra[0]),'B05 derived X')
            # Display transcription only. Production P03 remains independent.
            value=Decimal(extra[0])
            require(value==Decimal('64.607695154586736').quantize(value),'B05 display rounding')
            actual[extra[0]]-=1
        require(not any(actual.values()),'wrong design labels '+view)
    return result


def page_words(path):
    raw=subprocess.check_output(['pdftotext','-bbox',str(path),'-'],timeout=30)
    pages=ET.fromstring(raw).findall('.//{*}page')
    require(len(pages)==1,'single sheet')
    page=pages[0]
    mm=lambda value:float(value)*25.4/72
    require(abs(mm(page.get('width'))-420)<.5 and abs(mm(page.get('height'))-297)<.5,'A3 landscape')
    items=[]
    for word in page.findall('.//{*}word'):
        box=tuple(mm(word.get(k)) for k in ('xMin','yMin','xMax','yMax'))
        require(word.text and all(map(isfinite,box)) and box[0]<box[2] and box[1]<box[3],'PDF text bounds')
        items.append((word.text,box))
    check_gb_frame(items)
    return [(s.replace(' ','').replace(',','.'),(a,297-d,c,297-b)) for s,(a,b,c,d) in items]


def match(items,expected):
    used=set()
    boxes=[]
    for view,x,y,label in expected:
        nearby=[i for i,(s,(a,b,c,d)) in enumerate(items) if s and s in label
                and abs((a+c)/2-x)<22 and abs((b+d)/2-y)<22]
        # Poppler can split a suffix, reference parentheses or a degree sign.
        # Only consecutive fragments in reading order on a common line qualify.
        matches=set()
        for axis,sign in ((0,1),(1,1),(1,-1)):
            for first in nearby:
                base=items[first][1]
                other=1-axis
                col=[i for i in nearby if abs(items[i][1][other]-base[other])<1.5]
                col.sort(key=lambda i:sign*items[i][1][axis])
                group=[]
                for i in col[col.index(first):]:
                    group.append(i)
                    text=''.join(items[j][0] for j in group)
                    if not label.startswith(text):break
                    if text!=label:continue
                    rects=[items[j][1] for j in group]
                    a,b,c,d=[(min if k<2 else max)(r[k] for r in rects) for k in range(4)]
                    if hypot((a+c)/2-x,(b+d)/2-y)<=CENTER_MM:
                        matches.add((tuple(sorted(group)),(a,b,c,d)))
                    break
        where=f'{view} {label} at {x},{y}'
        require(len(matches)==1,'missing or ambiguous PDF label '+where)
        indices,rect=matches.pop()
        require(used.isdisjoint(indices),'PDF label reused '+where)
        used.update(indices)
        a,b,c,d=rect
        require(10<a<c<410 and 10<b<d<287 and (c<230 or b>66),'PDF label outside frame or in title '+where)
        boxes.append((where,rect))
    for (name,a),(other,b) in combinations(boxes,2):
        require(min(overlap(a,b))<=0,'PDF label overlap '+name+' / '+other)
    return len(boxes)


def verify_pair(folder,trial):
    expected=anchors(trial)
    for extension,key in FILES.items():
        path=folder/('demo-复核.'+extension)
        require(path.is_file() and not path.is_symlink() and path.stat().st_size>0 and
                sha256(path.read_bytes()).hexdigest()==trial[key], 'artifact mismatch '+extension)
    return match(page_words(folder/'demo-复核.pdf'),expected)


def collect(reports,data):
    trial=data['trial']
    fixture=trial['fixtureId']
    require(re.fullmatch('[a-f0-9]{32}',fixture),'fixture')
    anchors(trial)
    run=reports/'runs'/(data['mode']+'-'+data['runId'])
    destination=run/'pair'
    if destination.exists():
        require(destination.is_dir() and not destination.is_symlink(),'invalid archive')
        return verify_pair(destination,trial)
    with tempfile.TemporaryDirectory(dir=run) as tmp:
        folder=Path(tmp)/'pair'
        folder.mkdir()
        for ext in FILES:
            name='demo-复核.'+ext
            remote=f'{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}/demo-复核/{name}'
            subprocess.run(['scp','-q','-o','BatchMode=yes',remote,str(folder/name)],check=True,timeout=90)
        count=verify_pair(folder,trial)
        folder.rename(destination)
        return count
