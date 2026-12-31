"""TC-TAP-02. Measure the delivered M8 through/blind pair directly on the GB-A3 PDF."""
from io import BytesIO
from math import dist, radians, tan
import os
import re
import subprocess
from xml.etree.ElementTree import ParseError

from check_drawing import require
from check_h13_leaders import side
from check_installed_h07 import check_page
from check_mixed import check_gb_frame
from check_slots import segments
from h13_callouts import glyphs, shelf
from h13_threads import pdf_words


TIP = 20 + 3.4 / tan(radians(59))  # straight drill depth plus the 118° cone


def _mid(box):
    x, y, r, b = box
    return (x+r)/2, (y+b)/2


def _one(lines, start, end, reason, tol=.13):
    def match(a, b):
        return dist(a, start)<tol and dist(b, end)<tol
    count = sum(match(a,b) or match(b,a) for a,b in lines)
    require(count==1, f'TC-TAP-02 {reason}, found {count}')


def _dimensions(lines, words, left, bottom, scale):
    right, top = left+250*scale, bottom-150*scale
    # The side projection and its thickness dimension are separate from the
    # front outline. A number in a callout or the title block cannot stand in.
    walls = sorted(a[0] for p,q in lines for a,b in [sorted((p,q),key=lambda v:v[1])]
                   if abs(a[0]-b[0])<.05 and a[0]>right+5 and
                   abs(a[1]-top)<.15 and abs(b[1]-bottom)<.15)
    require(len(walls)==2 and abs(walls[1]-walls[0]-25*scale)<.1,
            'TC-TAP-02 side view must show 25 mm stock')
    for y in (top,bottom):
        _one(lines,(walls[0],y),(walls[1],y),'side view face')
    centres = [(text,*_mid(box)) for text,box in words]
    for label,x in (('250',(left+right)/2),('25',sum(walls)/2)):
        require(sum(t==label and abs(u-x)<3 and 3<top-v<45 for t,u,v in centres)==1,
                'TC-TAP-02 missing or repeated stock dimension '+label)
    for x in (0,35,90):
        require(sum(t==str(x) and abs(u-left-x*scale)<2 and 3<v-bottom<48 for t,u,v in centres)==1,
                'TC-TAP-02 X ordinate '+str(x))
    for y in (0,30,150):
        require(sum(t==str(y) and abs(v-bottom+y*scale)<2 and 3<u-right<48 for t,u,v in centres)==1,
                'TC-TAP-02 Y ordinate '+str(y))


def _leader(lines, centre, scale, site):
    # The pilot is a closed circle, the thread a partial concentric arc.
    # Exclude the diameter chord and the arrows when measuring each polygon.
    for radius,low,high in ((3.4,6.0,6.5),(4,4.2,5.8)):
        r = radius*scale
        angle = sum(dist(a,b)/r for a,b in lines if dist(a,b)<.6*r and
                    all(abs(dist(p,centre)-r)<.08 for p in (a,b)))
        require(low<angle<high, f'TC-TAP-02 X{site} missing or repeated Ø{radius*2:g} projection')
    hits = []
    for a,b in lines:
        length = dist(a,b)
        if length<=5 or abs(a[0]-b[0])<.05 or abs(a[1]-b[1])<.05:
            continue
        if dist(a,centre)>dist(b,centre):
            a,b = b,a
        if (abs(dist(a,centre)-3.4*scale)<.13 and abs(side(a,b,centre))/length<.15 and
                (a[0]-centre[0])*(b[0]-a[0])+(a[1]-centre[1])*(b[1]-a[1])>0):
            hits.append((a,b))
    require(len(hits)==1, f'TC-TAP-02 X{site} expected one pilot leader, found {len(hits)}')
    return hits[0]


def _blind_note(lines, words, leader):
    elbow = leader[1]
    left,right = shelf('TC-TAP-02 blind',elbow,lines,'p0')
    for offset,expected in ((-2.5,r'M8Z16'),(2.5,r'底孔D6\.80*Z20钻尖118°')):
        y = elbow[1]+offset
        tokens = []
        for text,box in words:
            x,v = _mid(box)
            if not (left<=x<=right and -2.5<=v-y<2.5):
                continue
            require(abs(v-y)<1 and left-.3<=box[0]<box[2]<=right+.3 and not re.search('[DZ]',text),
                    'TC-TAP-02 displaced blind text or textual symbol')
            tokens.append((box[0],box[2],text))
        strokes = [(a,b) for a,b in lines if all(left-.15<=x<=right+.15 and abs(v-y)<2.3 for x,v in (a,b))]
        tokens.extend((x,x,s) for x,s in glyphs(strokes,'TC-TAP-02 blind'))
        tokens.sort()
        label = ''.join(t for _,_,t in tokens)
        require(re.fullmatch(expected,label) and all(a[1]<=b[0]+.1 for a,b in zip(tokens,tokens[1:])),
                f'TC-TAP-02 wrong blind {"thread" if offset<0 else "pilot"} row {label}')


def _front_view(lines, words):
    from check_installed_bm02 import _front, _tap_row, _touches
    (left,bottom),scale = _front(lines)
    require(abs(scale-.5)<.001,'TC-TAP-02 expected 1:2 front view')
    _dimensions(lines,words,left,bottom,scale)
    leaders = [_leader(lines,(left+x*scale,bottom-30*scale),scale,x) for x in (35,90)]
    _tap_row(lines,words,leaders[0],'M8')
    _blind_note(lines,words,leaders[1])
    (a,b),(c,d) = leaders
    require(not (side(a,b,c)*side(a,b,d)<0 and side(c,d,a)*side(c,d,b)<0),
            'TC-TAP-02 crossed leaders')
    for x in (0,35,90):
        px = left+x*scale
        spans = [sorted((p[1],q[1])) for p,q in lines if abs(p[0]-px)<.1 and abs(q[0]-px)<.1
                 and min(p[1],q[1])<=bottom+.1 and max(p[1],q[1])>bottom+3]
        require(len(spans)==1, f'TC-TAP-02 missing or repeated X{x} witness')
        require(not any(_touches(u,v,px-.1,px+.1,*spans[0]) for u,v in leaders),
                f'TC-TAP-02 leader crosses X{x} witness')


def _section_frame(lines):
    # DrillLayout prefers the cut at Y=30 through both axes. Its independent
    # scale can be 1:1 or 1:2. Find both end faces before inspecting any tap.
    ends = [sorted((a,b),key=lambda p:p[1]) for a,b in lines if abs(a[0]-b[0])<.05
            and min(abs(abs(a[1]-b[1])-size) for size in (12.5,25))<.1]
    frames = []
    for a,b in ends:
        for c,d in ends:
            scale = (c[0]-a[0])/250
            if (min(abs(scale-1),abs(scale-.5))<.001 and abs(b[1]-a[1]-25*scale)<.1 and
                    abs(c[1]-a[1])<.1 and abs(d[1]-b[1])<.1):
                frames.append((a,b,scale))
    require(len(frames)==1,f'TC-TAP-02 expected one 250 × 25 axial section, found {len(frames)}')
    a,b,scale = frames[0]
    # The rear face is intact behind the blind drill. Its edge continues
    # from the right wall of the through pilot all the way to the end face.
    rear = [y for _,y in (a,b) for p,q in lines for l,r in [sorted((p,q))]
            if dist(l,(a[0]+38.4*scale,y))<.12 and dist(r,(a[0]+250*scale,y))<.12]
    require(len(rear)==1,'TC-TAP-02 missing or ambiguous rear face behind blind drill')
    direction = 1 if rear[0]==b[1] else -1
    opening = a[1] if direction==1 else b[1]
    def local(p):
        return (p[0]-a[0])/scale, (p[1]-opening)*direction/scale
    return [(local(p),local(q)) for p,q in lines], local, scale


def _termination(lines):
    # This is the transverse cosmetic-thread limit, not the cone shoulders
    # at 20 mm. Permit a split at a pilot wall or the centre, never a gap.
    spans = []
    for (x,z),(u,v) in lines:
        if abs(z-v)>.08 or not .15<z<19.85 or max(x,u)<=86 or min(x,u)>=94:
            continue
        spans.append((min(x,u),max(x,u),z))
    limit = 86
    for left,right,depth in sorted(spans):
        require(abs(depth-16)<.14 and abs(left-limit)<.14,
                f'TC-TAP-02 broken, doubled or misplaced M8 thread termination at depth {depth:.2f}')
        limit = right
    require(abs(limit-94)<.14,'TC-TAP-02 missing or incomplete M8 thread termination at 16 mm')


def _web_label(lines,words):
    # In the factory PDF only the digits are searchable. The two parentheses
    # are polylines above and below the rotated number, in paper mm.
    boxes = [box for t,box in words if t==f'{25-TIP:.2f}']
    require(len(boxes)==1,'TC-TAP-02 expected one 2.96 apex-to-back reference')
    box = boxes[0]
    x,y = _mid(box)
    require(abs(box[2]-box[0]-5.1)<.2 and abs(box[3]-box[1]-7)<.2,
            'TC-TAP-02 unrotated 2.96 reference')
    for direction in (-1,1):
        def inside(p):
            return abs(p[0]-x)<2.8 and 3.1<(p[1]-y)*direction<4.5
        def follows_curve(a,b):
            # An exported flat crown may be a single segment. Bound the
            # entire chord's deviation, including its interior extremum.
            width = b[0]-a[0]
            if width<=0:
                return False
            height = direction*(b[1]-a[1])
            curvature = .6/2.5**2
            vertex = x-a[0]-height/(2*curvature*width)
            for u in (0,width,min(width,max(0,vertex))):
                actual = direction*(a[1]-y)+height*(u/width)
                expected = 4.1-curvature*(a[0]+u-x)**2
                if abs(actual-expected)>=.14:
                    return False
            return True
        arcs = sorted(sorted((a,b)) for a,b in lines if inside(a) and inside(b))
        require(len(arcs)>=6 and abs(arcs[0][0][0]-x+2.5)<.15 and abs(arcs[-1][1][0]-x-2.5)<.15
                and abs(arcs[-1][1][0]-arcs[0][0][0]-5)<.1
                and all(a[1]==b[0] for a,b in zip(arcs,arcs[1:]))
                and all(follows_curve(a,b) for a,b in arcs),
                'TC-TAP-02 missing or broken 2.96 reference parenthesis')
    return box


def _web_rail(lines,rail,levels,y):
    # SOLIDWORKS can export a single extended line or split it at the
    # witnesses. Require one continuous path past both tips to the text.
    low,high = min(*levels,y),max(*levels,y)
    spans = []
    for a,b in lines:
        if abs(a[0]-b[0])>.04 or max(abs(p[0]-rail) for p in (a,b))>.1:
            continue
        start,end = sorted((a[1],b[1]))
        if min(end,high)-max(start,low)>.05:
            spans.append((max(start,low),min(end,high)))
    reached = low
    for start,end in sorted(spans):
        require(abs(start-reached)<.08,'TC-TAP-02 broken or repeated 2.96 dimension line')
        reached = end
    require(high-reached<.12,'TC-TAP-02 2.96 dimension line misses a witness or label')


def _web_reference(lines,words,local,scale):
    box = _web_label(lines,words)
    x,y = _mid(box)
    # The rail stays 6 paper mm left of the section. Determine its position
    # from the stock, independently of the label and its two witnesses.
    rail = -local((0,0))[0]*scale-6
    require(abs(x+2.5-rail)<.16,'TC-TAP-02 displaced 2.96 dimension rail or label')
    levels = []
    for name,depth,target in (('apex',TIP,90),('rear face',25,0)):
        hits = [(a,b) for p,q in lines for a,b in [sorted((p,q))]
                if abs(a[1]-b[1])<.05 and a[0]<rail<b[0] and
                dist(local(b),(target,depth))<.14]
        require(len(hits)==1,'TC-TAP-02 2.96 witness missing or repeated at '+name)
        a,b = hits[0]
        # Both native witnesses in rounds 93/94 entered the rotated digits,
        # even though the value, parentheses and attachment were correct.
        require(b[0]<box[0] or a[0]>box[2] or min(a[1],b[1])>y+4.3 or max(a[1],b[1])<y-4.3,
                f'TC-TAP-02 2.96 {name} witness overlaps reference text')
        levels.append(a[1])
    offset = (local((x,y))[1]-25)*scale
    require(min(abs(offset-target) for target in (6,10,14))<.25,
            'TC-TAP-02 2.96 label must lie outside the rear face')
    _web_rail(lines,rail,levels,y)


def _section_geometry(lines):
    cut,local,scale = _section_frame(lines)
    # Local coordinates in model mm start on the opening face. The 20 mm
    # cylindrical walls, apex, cosmetic lines and limit must all be visible.
    for x,end,thread in ((35,25,25),(90,20,16)):
        for sign in (-1,1):
            pilot,major = x+sign*3.4,x+sign*4
            _one(cut,(pilot,0),(pilot,end),f'X{x} Ø6.8 pilot wall to {end} mm')
            _one(cut,(major,0),(major,thread),f'X{x} M8 major diameter to {thread} mm')
            if x==90:
                _one(cut,(pilot,20),(90,TIP),'blind drill 118° flank',.08)
    _termination(cut)
    # Reject a mere outline or a side view masquerading as a cut.
    for low,high in ((0,31.6),(94,250)):
        hatch = [(p,q) for p,q in cut if all(low-.1<=x<=high+.1 and -.1<=z<=25.1 for x,z in (p,q))
                 and dist(p,q)>4 and abs(abs(p[0]-q[0])-abs(p[1]-q[1]))<.15]
        require(len(hatch)>=2, f'TC-TAP-02 missing section hatching near X{low}')
    return local,scale


def _axial_section(lines, words):
    local,scale = _section_geometry(lines)
    _web_reference(lines,words,local,scale)


def check_vectors(lines, words):
    check_gb_frame(words)
    text = ''.join(t for t,_ in words)
    require([t for t,box in words if t=='1:2' and box[0]>330 and box[1]>240]==['1:2'],
            'TC-TAP-02 title scale 1:2')
    require(len(re.findall('[MＭ]',text,re.I))==2 and text.count('底孔')==text.count('钻尖')==1 and
            not re.search(r'贯|穿|深|[×xX]|6H|[LR]H|销孔|配合',text,re.I),
            'TC-TAP-02 missing, repeated or unexpected tap qualifiers')
    require(re.findall(r'([A-Z])\s*[-–—−]\s*\1',text)==['A'],'TC-TAP-02 expected one A-A caption')
    _front_view(lines,words)
    _axial_section(lines,words)


def check_depth_pdf(raw: bytes) -> None:
    require(isinstance(raw,bytes) and raw,'TC-TAP-02 missing PDF bytes')
    try:
        info = subprocess.check_output(['pdfinfo','-'],input=raw,timeout=15,
                                       env=dict(os.environ,LC_ALL='C')).decode(errors='replace')
        check_page(info,'420x297')
        svg = subprocess.check_output(['pdftocairo','-svg','-','-'],input=raw,timeout=30)
        lines = list(segments(BytesIO(svg)))
        words = pdf_words(raw)
    except (OSError,subprocess.SubprocessError,ParseError) as exc:
        require(False,f'TC-TAP-02 cannot read original PDF vectors or text: {exc}')
    check_vectors(lines,words)
