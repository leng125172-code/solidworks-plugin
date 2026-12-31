"""Check a single front H08 or H12 callout in an unmodified installed export."""
from io import BytesIO
from math import dist
import re
import subprocess

from check_drawing import require
from check_h13_leaders import side
from check_slots import segments
from h13_callouts import check_rows
from h13_threads import pdf_words


def _front(lines, site):
    # The isolated fixtures retain the H13 stock, but not necessarily the
    # same paper scale or origin. Ignore the detached 120 mm dimension line.
    horizontal = [sorted((a,b)) for a,b in lines if abs(a[1]-b[1])<.05 and abs(a[0]-b[0])>54]
    vertical = [sorted((a,b),key=lambda p:p[1]) for a,b in lines
                if abs(a[0]-b[0])<.05 and abs(a[1]-b[1])>40]
    fronts = []
    for left,right in horizontal:
        scale = (right[0]-left[0])/120
        top = [(p[0], p[1]-90*scale) for p in (left,right)]
        if all(any(dist(a,t)<.2 and dist(b,p)<.2 for a,b in vertical)
               for t,p in zip(top,(left,right))) and any(
                   dist(a,top[0])<.2 and dist(b,top[1])<.2 for a,b in horizontal):
            fronts.append((left,scale))
    require(len(fronts)==1,site+' missing or ambiguous front outline')
    return fronts[0]


def check_single_callout(lines, words, index):
    require(type(index) is int and index in (8,12),'single bore index')
    site = f'H{index:02d}'
    text = ''.join(word for word,_ in words)
    require(not re.search(r'([A-Z])\s*[-–—−]\s*\1|剖[面视]',text),
            site+' unexpected section caption')
    expected = (1,1,1,0,0) if index==8 else (0,0,0,1,1)
    require(tuple(text.count(key) for key in ('锥孔','锥度','穿','锥肩','钻尖'))==expected,
            site+' missing, mixed or repeated bore annotations')

    # Printed Y increases downwards. The leader must start at the external
    # opening, never the smaller coaxial rim. Check the shaft independently
    # of text so even a second unlabelled leader fails.
    (left,bottom),scale = _front(lines,site)
    y,r = (45,5) if index==8 else (15,7)
    centre = (left+105*scale,bottom-y*scale)
    elbows = []
    for a,b in lines:
        if abs(a[0]-b[0])<=1 or abs(a[1]-b[1])<=1 or dist(a,b)<=5:
            continue
        if dist(a,centre)>dist(b,centre):
            a,b = b,a
        if (abs(dist(a,centre)-r*scale)<.2 and abs(side(a,b,centre))/dist(a,b)<.2
                and (a[0]-centre[0])*(b[0]-a[0])+(a[1]-centre[1])*(b[1]-a[1])>0):
            elbows.append(b)
    require(len(elbows)==1,site+' missing or ambiguous exterior leader')
    check_rows(site,elbows[0],lines,words)


def check_single_pdf(raw,index):
    svg = subprocess.run(['pdftocairo','-svg','-','-'],input=raw,stdout=subprocess.PIPE,
                         check=True,timeout=30).stdout
    check_single_callout(list(segments(BytesIO(svg))),pdf_words(raw),index)
