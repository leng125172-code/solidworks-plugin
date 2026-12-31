"""Read H13's printed symbols and text from the same native A3 PDF.

This is the 4 mm lettering fixture only. The symbols are strokes, not
searchable characters. Tie each line of text to its own leader shelf.
"""
from collections import defaultdict
from math import atan2, dist, pi
from check_drawing import require

# Independent requirements, in model site order, from examples/H13.properties.
# D = diameter, Z = depth, U = counterbore, V = countersink.
ROWS = {
    'H01': ('D8贯穿',),
    'H02': ('D10Z12','平底'),
    'H03': ('D8Z12钻尖118°',),
    'H04': ('D7贯穿','UD13Z5'),
    'H05': ('D7贯穿','反面UD13Z5'),
    'H06': ('D7贯穿','VD14X90°'),
    'H07': ('D6贯穿','D10Z10','UD15Z4'),
    'H08': ('锥孔D10/D8贯穿','锥度1:10'),
    'H09': ('D8贯穿销孔配合H7',),
    'H10': ('M10',),
    'H11': ('M10Z12','底孔D8.50Z16钻尖118°'),
    'H12': ('D8Z14','UD14Z4锥肩90°钻尖118°'),
}

# Only for explicitly requested, archived pre-P0 drawings. Never infer the
# expected rule from the PDF being checked, or retry a P0 failure as legacy.
LEGACY_THREADS = {
    'H10': ('M10X1.5-6H贯穿','底孔D8.50贯穿'),
    'H11': ('M10X1.5-6HZ12','底孔D8.50Z16钻尖118°'),
}


def shelf(site, elbow, lines, thread_format):
    require(thread_format in ('p0','legacy'),'unknown H13 thread format')
    # With 4 mm lettering the three characters M10 span about 5.3 mm.
    # Retain the original minimum for all other notes and archived sheets.
    minimum=5 if site=='H10' and thread_format=='p0' else 10
    shelves=[(min(a[0],b[0]),max(a[0],b[0])) for a,b in lines
             if abs(a[1]-b[1])<.05 and abs(a[0]-b[0])>minimum and min(dist(elbow,a),dist(elbow,b))<.1]
    require(len(shelves)==1,site+' missing or ambiguous shelf')
    return shelves[0]


def consume_ring(arcs, centre, site):
    # A set of disconnected dots can cover every angular sector. Require
    # one closed polygon, with no missing, doubled or detached segments.
    links=defaultdict(set)
    sectors=set()
    for a,b in arcs[:]:
        if any(abs(dist(p,centre)-1.38)>=.19 for p in (a,b)):
            continue
        require(a!=b and b not in links[a],site+' repeated diameter arc')
        arcs.remove((a,b))
        links[a].add(b)
        links[b].add(a)
        for x,y in (a,b):
            angle=atan2(y-centre[1],x-centre[0])
            sectors.add(int((angle+pi)*8/pi)%16)
    require(len(sectors)==16 and all(len(v)==2 for v in links.values()),site+' incomplete diameter circle')
    pending=[next(iter(links))]
    while pending:
        pending.extend(links.pop(pending.pop(),()))
    require(not links,site+' disconnected diameter circle')


def glyphs(strokes, site):
    # Coordinates in mm, y increases down the paper. Capture the whole
    # stroke group so an isolated slash cannot stand in for a diameter.
    near=lambda a,b: abs(a-b)<.19
    pieces=[tuple(sorted((a,b))) for a,b in strokes if dist(a,b)>.65]
    arcs=[(a,b) for a,b in strokes if dist(a,b)<=.65]
    def consume(p,q):
        matches=[(a,b) for a,b in pieces if min(max(dist(a,p),dist(b,q)),
                                               max(dist(a,q),dist(b,p)))<.23]
        require(len(matches)==1,site+' incomplete or repeated symbol')
        pieces.remove(matches[0])
    tokens=[]
    while pieces:
        (x,y),(r,v)=min(pieces)
        dx,dy=r-x,v-y
        if near(dx,1.58) and near(dy,-3.95):
            consume((x,y),(r,v))
            cx,cy=(x+r)/2,(y+v)/2
            consume_ring(arcs,(cx,cy),site)
            tokens.append((cx,'D'))
        elif near(dx,3.16) and near(dy,0):
            mx=(x+r)/2
            tip=(mx,y+3.16)
            consume((x,y),(r,v))
            consume((mx,y),tip)
            for offset in (-1.18,1.18):
                consume((mx+offset,y+1.28),tip)
            tokens.append((mx,'Z'))
        elif near(dx,0) and near(dy,3.16):
            consume((x,y),(r,v))
            consume((r,v),(r+6.32,v))
            consume((r+6.32,v),(r+6.32,y))
            tokens.append((r+3.16,'U'))
        elif near(dx,3.16) and near(dy,3.16):
            consume((x,y),(r,v))
            consume((r,v),(x+6.32,y))
            tokens.append((r,'V'))
        else:
            raise ValueError(f'{site} unexpected symbol stroke {dx:.2f}/{dy:.2f}')
    require(not arcs,site+' unpaired PDF symbol strokes')
    return tokens


def check_rows(site, elbow, lines, words, *, thread_format='p0'):
    left,right=shelf(site,elbow,lines,thread_format)
    expected=LEGACY_THREADS[site] if thread_format=='legacy' and site in LEGACY_THREADS else ROWS[site]
    rows=[[] for _ in range(max(2,len(expected)))]
    for word,(x0,y0,x1,y1) in words:
        if not left<=(x0+x1)/2<=right:
            continue
        y=(y0+y1)/2-elbow[1]
        if -5<=y<5*(len(rows)-1):
            index=int((y+5)//5)
            require(abs(y-(5*index-2.5))<1,site+' text displaced')
            require(not any(c in word for c in 'DZUV'),site+' text cannot replace a vector symbol')
            rows[index].append((x0,word))
    for i,tokens in enumerate(rows):
        y=elbow[1]+5*i-2.5
        nearby=[(a,b) for a,b in lines if all(left-.15<=p[0]<=right+.15 and abs(p[1]-y)<2.3 for p in (a,b))]
        tokens.extend(glyphs(nearby,site))
        value=''.join(t for _,t in sorted(tokens)).replace('完全贯穿','贯穿').replace('×','X').replace('–','-')
        require(value==(expected[i] if i<len(expected) else ''),f'{site} wrong printed row {i+1}: {value}')


def check_all(leaders, lines, words, *, thread_format='p0'):
    require(set(leaders)==set(ROWS),'missing H13 leader')
    for site,(_,elbow) in leaders.items():
        check_rows(site,elbow,lines,words,thread_format=thread_format)
