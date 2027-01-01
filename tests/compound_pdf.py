"""TC-TAP-04. Check the two front rims, pilots, threads and linked shelves in paper mm."""
from collections import defaultdict
from math import atan2, dist, tau

from check_drawing import require
from check_h13_leaders import side
from h13_callouts import glyphs


def _projection(lines,centre,radius,thread,site):
    # Exclude centre marks and diameter chords. Require exactly one connected
    # polygon for each rim and pilot, and an open arc for the cosmetic thread.
    links=defaultdict(set)
    angle=0
    for a,b in lines:
        if dist(a,b)>=.6*radius or max(abs(dist(p,centre)-radius) for p in (a,b))>=.08:
            continue
        require(a!=b and b not in links[a],site+' duplicated arc')
        links[a].add(b)
        links[b].add(a)
        u,v=[(x-centre[0],y-centre[1]) for x,y in (a,b)]
        angle+=atan2(abs(u[0]*v[1]-u[1]*v[0]),u[0]*v[0]+u[1]*v[1])
    degrees=[len(v) for v in links.values()]
    require((4.2<angle<5.8 if thread else abs(angle-tau)<.02) and max(degrees)<=2 and
            degrees.count(1)==(2 if thread else 0),site+' missing or broken projection')
    todo=[next(iter(links))]
    while todo:
        todo.extend(links.pop(todo.pop(),()))
    require(not links,site+' disconnected projection')


def _counterbore(strokes, centres, site):
    # H13 uses 4 mm lettering. The compound note also prints at 3.5 mm.
    # Select one fixed size from the U base; never fit individual strokes.
    bases=[abs(a[0]-b[0]) for a,b in strokes if abs(a[1]-b[1])<.05 and abs(a[0]-b[0])>5]
    require(len(bases)==1 and centres,site+' missing or repeated counterbore base or digits')
    sizes=[s for s in (3.5/4,1) if abs(bases[0]-6.32*s)<.08]
    require(len(sizes)==1,site+' counterbore size')
    s=sizes[0]
    symbols=glyphs([((x/s,y/s),(u/s,v/s)) for (x,y),(u,v) in strokes],site)
    require([k for _,k in symbols]==['U','D','Z'],site+' counterbore symbols')
    # Confirm the complete glyph extents and their alignment with both
    # numbers. Protect both the nominal and printed extents from overlap.
    for (cx,k),(width,height) in zip(symbols,((6.32,3.16),(2.76,3.95),(3.16,3.16))):
        points=[p for line in strokes for p in line if abs(p[0]-cx*s)<width*s/2+.1]
        require(points,site+' missing symbol')
        xx,yy=zip(*points)
        require(abs(max(xx)-min(xx)-width*s)<.08 and abs(max(yy)-min(yy)-height*s)<.08 and
                all(abs((max(yy)+min(yy))/2-c)<.2 for c in centres),site+' symbol size or position')
        if k=='D':
            cy=(max(yy)+min(yy))/2
            require(all(abs(dist(p,(cx*s,cy))-1.38*s)<.09 for a,b in strokes
                        if dist(a,b)<=.65*s for p in (a,b)),site+' distorted diameter circle')
        yield min(min(xx),(cx-width/2)*s),max(max(xx),(cx+width/2)*s),k


def check_site(lines,words,leader,centre,scale,x,rim):
    from check_installed_bm02 import _touches
    site=f'TC-TAP-04 X{x}'
    for diameter in (5,6,rim):
        _projection(lines,centre,diameter*scale/2,diameter==6,site+f' Ø{diameter}')
    require(abs(dist(leader[0],centre)-rim*scale/2)<.08,site+' wrong rim')
    # A second arrow to the internal pilot or the thread cannot be excused
    # by an otherwise correct leader on the outer rim.
    for a,b in lines:
        if dist(a,b)<=5 or abs(a[0]-b[0])<.05 or abs(a[1]-b[1])<.05:
            continue
        if dist(a,centre)>dist(b,centre):
            a,b=b,a
        if (a,b)!=leader and dist(a,centre)<rim*scale/2+.2 and abs(side(a,b,centre))<.2*dist(a,b):
            raise ValueError(site+' extra leader')
    elbow=leader[1]
    shelves=[sorted((a,b)) for a,b in lines if abs(a[1]-b[1])<.05 and abs(a[0]-b[0])>3
             and min(dist(elbow,a),dist(elbow,b))<.1]
    require(len(shelves)==1,site+' missing or repeated shelf')
    (left,y),(right,_)=shelves[0]
    rows=[[],[]]
    used=set()
    centres=[]
    for index,(text,(a,top,b,bottom)) in enumerate(words):
        dy=(top+bottom)/2-y
        if b<=left-.3 or a>=right+.3 or not -5<=dy<5:
            continue
        require(left-.3<=a<b<=right+.3 and abs(abs(dy)-2.5)<1 and
                all(c not in text for c in 'UDVZ'),site+' displaced text or textual symbol')
        rows[int(dy>0)].append((a,b,text))
        if dy>0:
            centres.append((top+bottom)/2)
        used.add(index)
    strokes=[]
    for a,b in lines:
        if sorted((a,b))==shelves[0] or (a,b)==leader or (b,a)==leader:
            continue
        if x==90 and all(left-.15<=u<=right+.15 and abs(v-y-2.5)<2.3 for u,v in (a,b)):
            strokes.append((a,b))
        else:
            require(not _touches(a,b,left,right,y-5,y+5),site+' interference or extra symbol')
    if x==90:
        rows[1].extend(_counterbore(strokes,centres,site))
    for row,expected in zip(rows,('M6','1X45°' if x==35 else 'UD10Z5')):
        row.sort()
        text=''.join(t for _,_,t in row).replace('×','X').replace('x','X')
        require(text==expected,f'{site} expected {expected}, got {text}')
        require(all(a[1]<=b[0]+.1 for a,b in zip(row,row[1:])),site+' overlapping text or symbols')
    return used


def check_dimensions(lines,words,tap_words,left,bottom,scale):
    right,top=left+250*scale,bottom-150*scale
    walls=sorted(a[0] for p,q in lines for a,b in [sorted((p,q),key=lambda v:v[1])]
                 if abs(a[0]-b[0])<.05 and a[0]>right+5 and
                 abs(a[1]-top)<.15 and abs(b[1]-bottom)<.15)
    require(len(walls)==2 and abs(walls[1]-walls[0]-15*scale)<.1,'TC-TAP-04 side view thickness')
    for v in (top,bottom):
        require(sum(dist(a,(walls[0],v))<.13 and dist(b,(walls[1],v))<.13
                    for p,q in lines for a,b in [sorted((p,q))])==1,'TC-TAP-04 missing side edge')
    # Bound the dimension area to exclude the GB frame and title block.
    # Detached pilot depths, duplicate notes or a stray third line fail here.
    labels=[(t,(x+r)/2,(y+b)/2) for i,(t,(x,y,r,b)) in enumerate(words)
            if i not in tap_words and 10<(x+r)/2<walls[1]+10 and 10<(y+b)/2<min(230,bottom+48)]
    require(sorted(t for t,_,_ in labels)==sorted('0 0 35 90 30 150 15 250'.split()),
            'TC-TAP-04 extra or missing dimension text')
    for label,u in (('250',(left+right)/2),('15',sum(walls)/2)):
        require(sum(t==label and abs(x-u)<3 and 3<top-y<45 for t,x,y in labels)==1,
                'TC-TAP-04 stock dimension '+label)
    for u in (0,35,90):
        require(sum(t==str(u) and abs(x-left-u*scale)<2 and 3<y-bottom<48 for t,x,y in labels)==1,
                f'TC-TAP-04 X{u} ordinate')
    for v in (0,30,150):
        require(sum(t==str(v) and abs(y-bottom+v*scale)<2 and 3<x-right<48 for t,x,y in labels)==1,
                f'TC-TAP-04 Y{v} ordinate')
