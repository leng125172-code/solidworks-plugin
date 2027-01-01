"""P05/P06 installed menu PDF checks for the two approved +X/+Y fixtures.

The referenced CAD entities, section areas and source digests are checked
separately in the native receipt. Never infer design intent from this PDF.
"""
from collections import Counter, defaultdict
from itertools import combinations
import math
import re

from check_arcslot import crosses_label, ink_extents, text_layer
from check_drawing import require
from check_finish import PT_MM, RATIO, SHEETS, check_boss_symbol, nominal


MODES=tuple('eng'+site+entry for site in ('deepchannel','crosschannel') for entry in ('part','drawing'))


def _text(content,count):
    """SW 29.5.1 may interrupt the text once per stroked diameter.

    Make one text object for ink_extents. Validate every graphics gap
    against the same restricted operators used for the P08 diameter.
    A subsequent check compares all text positions with the original.
    """
    n=content.count(b'BT')
    require(content.startswith(b'BT') and 1<=n<=count+1 and content.count(b'ET')==n,
            'channel PDF text objects')
    parts=content.split(b'BT')[1:]
    runs=[]
    pen=None
    for i,part in enumerate(parts):
        run,end,gap=part.partition(b'ET')
        require(end and b'ET' not in gap,'channel PDF text order')
        runs.append(run)
        if i+1<len(parts):
            # The pen and stroke colour may already be set by the first Ø.
            if i and gap.strip().startswith(b'q '):
                gap=pen+gap.lstrip()
            text_layer(b'BT\nET'+gap+b'BT\nET',split_diameter=True)
            pen=gap[:gap.index(b'q ')]
    return b'BT'+b'\n1 0 0 1 0 0 Tm\n'.join(runs)+b'ET'


def _line(word,box,axis,lines,k):
    """Return dimension endpoints on the measured axis, in PDF points."""
    vertical=axis=='V'
    left,top,right,bottom=box
    lo,hi,base=(top,bottom,right) if vertical else (left,right,bottom)
    found=[]
    for (x,y),(u,v) in lines:
        if vertical:
            x,y,u,v=y,x,v,u
        if (abs(y-v)<.05 and abs(y-base)<3 and min(x,u)<lo<hi<max(x,u)
                and abs(x+u-lo-hi)<4):
            found.append((min(x,u),max(x,u),y))
    require(len(found)==1 and abs((found[0][1]-found[0][0])*PT_MM-int(word)*k)<.1,
            'channel printed span '+word+axis)
    return found[0]


def _leader(lines,centre,radius,local,label,side_box):
    """Follow the actual diameter, arrow tip, elbow and horizontal shelf."""
    cx,cy=local(centre)
    paths=[tuple(map(local,line)) for line in lines]
    def rim(p):
        return abs(math.dist(p,(cx,cy))-radius)<.13
    ring=defaultdict(set)
    chords=[]
    shelves=[]
    for (a,b),(p,q) in zip(lines,paths):
        length=math.dist(p,q)
        if rim(p) and rim(q):
            if 0<length<radius*.6:
                a,b=tuple(a),tuple(b)
                require(b not in ring[a],'channel duplicate rim stroke '+label)
                ring[a].add(b)
                ring[b].add(a)
            elif (abs(length-2*radius)<.13 and
                  math.hypot(p[0]+q[0]-2*cx,p[1]+q[1]-2*cy)<.18):
                chords.append((p,q))
        (x,y),(u,v)=sorted((p,q))
        if abs(y-v)<.05 and abs(y-1)<.15 and -8<x<-4 and u>0:
            shelves.append(((x,y),u))
    require(len(chords)==len(shelves)==1,'channel chord and shelf '+label)
    elbow,end=shelves[0]
    distance=math.dist((cx,cy),elbow)
    require(distance>radius+4,'short channel leader '+label)
    ux,uy=(elbow[0]-cx)/distance,(elbow[1]-cy)/distance
    tip=(cx+radius*ux,cy+radius*uy)
    require(any(math.dist(p,tip)<.12 for p in chords[0]),'off-axis diameter '+label)
    legs=[(a,b) for line in paths for a,b in (line,line[::-1])
          if math.dist(a,tip)<.12 and math.dist(b,elbow)<.08]
    require(len(legs)==1,'missing or duplicate channel leader '+label)
    left,right=legs[0]
    wings=[]
    for line in paths:
        for a,b in (line,line[::-1]):
            if math.dist(a,left)>.07:
                continue
            x,y=b[0]-a[0],b[1]-a[1]
            if abs(x*ux+y*uy-4.05)<.16 and abs(abs(y*ux-x*uy)-.5)<.12:
                wings.append(y*ux-x*uy)
    require(len(wings)==2 and min(wings)<0<max(wings),'channel arrow '+label)
    if side_box:
        # The sloping segment must already be outside the stock at its
        # top edge. The thickness dimension and section arrows sit above it.
        x,y=local(side_box)
        require(right[1]<y<left[1] and
                left[0]+(right[0]-left[0])*(left[1]-y)/(left[1]-right[1])>x+.5,
                'channel leader crosses thickness or section rail')
    angles=sorted(math.atan2(y-centre[1],x-centre[0]) for x,y in ring)
    require(len(angles)>=12 and all(len(n)==2 for n in ring.values()) and
            max(b-a for a,b in zip(angles,angles[1:]+[angles[0]+math.tau]))<.65,
            'channel broken or missing rim '+label)
    pending=[next(iter(ring))]
    while pending:
        pending.extend(ring.pop(pending.pop(),()))
    require(not ring,'channel disconnected rim '+label)
    return end


def _callout(label,body,lines,centre,scale,side_box=None):
    """Bind the signed through suffix and Ø to the same measured rim."""
    # The installed SW 2021 exporter can emit the literal separator in
    # "4 贯穿 X+端" within one span. Never merge a split numeric token.
    candidates=[i for i,(word,*_) in enumerate(body) if re.match(label[0]+r'(?:\.0+)?(?: ?贯|$)',word)]
    require(len(candidates)==1,'channel diameter '+label)
    index=candidates[0]
    _,_,axis,origin=body[index]
    check_boss_symbol(lines,origin,axis)
    ux,uy=axis
    def local(p):
        x,y=(p[0]-origin[0])*PT_MM,(p[1]-origin[1])*PT_MM
        return (x*ux+y*uy,y*ux-x*uy)
    require(math.dist(axis,(1,0))<.001,'channel horizontal text '+label)
    shelf=_leader(lines,centre,int(label[0])*scale/2,local,label,side_box)
    # Font changes can separate the Chinese suffix from ASCII text. Only
    # combine consecutive runs on the same baseline, with a bounded gap.
    nearby=[]
    for i,(word,box,direction,pos) in enumerate(body):
        x,y=local(pos)
        if math.dist(direction,axis)<.001 and abs(y)<.12 and 0<=x<33:
            end=max(local((a,b))[0] for a in box[::2] for b in box[1::2])
            nearby.append((x,i,word,end))
    value=''
    consumed=[]
    last=0
    for x,i,word,end in sorted(nearby):
        if value==label:
            break
        require((consumed or i==index) and -1.5<x-last<2.5,'channel displaced suffix '+label)
        value+=re.sub(r'\s','',word)
        last=end
        consumed.append(i)
    value=re.sub(r'^([46])\.0+贯',r'\1贯',value)
    require(value==label,'channel signed through suffix '+label)
    require(abs(shelf-last)<1.5,'channel shelf end '+label)
    return set(consumed)


def check_print(words,lines,ratio,mode,sheet,width,height):
    """Words are (text, bbox, baseline, origin). All coordinates are PDF points."""
    require(mode in MODES,'channel PDF mode')
    cross=mode.startswith('engcrosschannel')
    require(isinstance(ratio,str) and re.fullmatch(RATIO,ratio),'channel ratio')
    numerator,denominator=map(int,ratio.split(':'))
    k=numerator/denominator
    require(sheet in SHEETS and abs(width*PT_MM-SHEETS[sheet])<.2 and abs(height*PT_MM-297)<.2,
            'channel paper')
    margin=10/PT_MM
    title_x=width-190/PT_MM if SHEETS[sheet]==420 else margin
    title_y=height-66/PT_MM
    inside=[(i,nominal(text),box,axis,pos) for i,(text,box,axis,pos) in enumerate(words)
            if text.strip() and margin<box[0]<box[2]<width-margin and margin<box[1]<box[3]<height-margin]
    headers=[box for _,word,box,_,_ in inside if word=='比例']
    require(len(headers)==1 and headers[0][0]>=title_x and headers[0][1]>=title_y,'channel scale header')
    l,_,r,b=headers[0]
    require([word for _,word,(x,y,u,_),_,_ in inside if l<=(x+u)/2<=r and b<y<b+36]==[ratio],
            'channel printed scale')
    indexes=[i for i,_,box,_,_ in inside if box[2]<title_x or box[3]<title_y]
    body=[(nominal(words[i][0]),*words[i][1:]) for i in indexes]
    dims={}
    for word,box,axis,_ in body:
        require(abs(math.hypot(*axis)-1)<1e-4,'channel baseline')
        if word not in ('66','40','16','8','20','33'):
            continue
        key=word+('H' if abs(axis[1])<1e-5 else 'V' if abs(axis[0])<1e-5 else '?')
        require(key not in dims,'channel repeated '+key)
        dims[key]=_line(word,box,key[-1],lines,k)
    expected={'66H','40V','16H','8H','20V'}
    require(set(dims)==(expected|{'33H','8V'} if cross else expected),'channel dimensions and directions')
    def mid(name):
        a,b,_=dims[name]
        return (a+b)/2
    def near(value,options):
        return any(abs((value-t)*PT_MM)<.15 for t in options)
    side=(mid('16H'),mid('40V'))
    require(dims['16H'][0]>dims['66H'][1] and near(side[0],dims['8H'][:2]) and
            near(side[1],dims['20V'][:2]) and
            any(near(t,dims['16H'][:2]) for t in dims['8H'][:2]) and
            any(near(t,dims['40V'][:2]) for t in dims['20V'][:2]),'channel side location')
    callouts=[_callout('4贯穿X+端',body,lines,side,k,(dims['16H'][1],dims['40V'][0]))]
    if cross:
        # The top view projects X horizontally. Its 8 mm mark is vertical,
        # independent of the side view's horizontal 8 mm mark.
        top_x=mid('66H')
        require(near(top_x,dims['33H'][:2]) and
                any(near(t,dims['66H'][:2]) for t in dims['33H'][:2]) and
                dims['8V'][0]>dims['40V'][1] and dims['8V'][2]<dims['66H'][0],
                'channel top location')
        # The vertical dimension goes from the projected Z minimum to the centre.
        # Prove which end is centred from the two complete horizontal stock edges.
        y_edges=[y for (x,y),(u,v) in lines if abs(y-v)<.05 and
                 near(min(x,u),[dims['66H'][0]]) and near(max(x,u),[dims['66H'][1]])]
        centres=[t for t in dims['8V'][:2] if all(near(t+s*k*8/PT_MM,y_edges) for s in (-1,1))]
        require(len(centres)==1,'channel top 8 centre')
        callouts.append(_callout('6贯穿Y+端',body,lines,(top_x,centres[0]),k))
    used=set().union(*callouts)
    labels=Counter(word for i,(word,*_) in enumerate(body) if i not in used)
    rest=Counter({'A':2,'A-A':1})+Counter(name[:-1] for name in expected)
    if cross:
        rest.update(('8','33'))
    require(labels==rest or labels==rest+Counter([ratio]),'channel extra or absent text')
    for i,j in combinations(range(len(body)),2):
        if any({i,j}<=group for group in callouts):
            continue
        a,b=body[i][1],body[j][1]
        require(min(a[2],b[2])<=max(a[0],b[0]) or min(a[3],b[3])<=max(a[1],b[1]),
                'channel overlapping labels')
    return indexes


def check_channel_pdf(raw,ratio,mode,sheet):
    import pymupdf
    require(mode in MODES,'channel mode')
    flags=pymupdf.TEXTFLAGS_TEXT|pymupdf.TEXT_INHIBIT_SPACES
    def runs(page):
        return [(s,l['dir']) for b in page.get_text('dict',flags=flags)['blocks']
                for l in b.get('lines',[]) for s in l['spans']]
    def words(rows):
        return [(s['text'],s['bbox'],axis,s['origin']) for s,axis in rows]
    with pymupdf.open(stream=raw,filetype='pdf') as doc, pymupdf.open() as private:
        require(len(doc)==1,'channel single sheet')
        page=doc[0]
        require(page.rotation==0 and page.cropbox==page.mediabox,'channel original sheet')
        source=words(runs(page))
        strokes=[]
        for path in page.get_drawings():
            if path['type'] not in ('s','fs'):
                continue
            for op,*points in path['items']:
                require(op=='l','channel unknown PDF stroke')
                strokes.append((*points,path['width']))
        selected=check_print(source,[(a,b) for a,b,_ in strokes],ratio,mode,sheet,page.rect.width,page.rect.height)
        private.insert_pdf(doc)
        sample=private[0]
        sample.clean_contents()
        private.update_stream(sample.get_contents()[0],_text(page.read_contents(),2 if 'cross' in mode else 1))
        rendered=runs(sample)
        require(source==words(rendered),'channel text changed on isolation')
        for i in selected:
            span,axis=rendered[i]
            quad=pymupdf.recover_quad(axis,span)
            left,right,below,above=ink_extents(sample,quad,span['origin'],axis)
            origin=tuple(x+left*u for x,u in zip(span['origin'],axis))
            require(not any(crosses_label(a,b,origin,axis,right-left,above,below,pen)
                            for a,b,pen in strokes),'channel line crossing '+span['text'])
