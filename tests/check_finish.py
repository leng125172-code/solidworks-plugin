"""Check installed P01–P08/P11/X10 menu receipts and unmodified SOLIDWORKS PDF sheets.

The printed labels do not establish association, visual approval or physical print acceptance.
"""
from collections import Counter
from itertools import combinations
import math
import re

from check_arcslot import crosses_label, ink_extents
from check_drawing import require
from h13_callouts import glyphs


# The column order also fixes WorkMarks/SavedMarks. In the section view Y
# projects vertically, Z horizontally. The equal legs must cover both axes.
STOCK=(('66','H'),('40','V'),('16','H'))
CASES={
    'raisedstep':('STEP',(('12','H'),('20','V'))),
    'raisedboss':('BOSS',(('12','H'),('33','H'),('20','V'),('Ø24','D'))),
    'raisedrib':('RIB',(('14','H'),('4','V'),('18','V'))),
    'eqbevel':('LEGS',(('3','V'),('3','H'))),
    'difbevel':('LEGS',(('6','V'),('3','H'))),
    'outerround':('OUTER',(('R6','R'),)),
    'innerround':('INNER',(('20','V'),('12','H'),('R5','R'))),
    'angley':('ANGLE_Y',(('6','V'),('26.5651°','A'))),
    'anglez':('ANGLE_Z',(('3','H'),('63.4349°','A'))),
}
CHANNEL_SITES=('deepchannel','crosschannel')
FINISH_SITES=tuple(CASES)+CHANNEL_SITES
FINISH_MODES=tuple('eng'+site+entry for site in FINISH_SITES for entry in ('part','drawing'))
SHEETS={'210x297':210,'420x297':420}
RATIO=r'[1-9][0-9]*:[1-9][0-9]*'
PT_MM=25.4/72


def site_of(mode):
    require(mode in FINISH_MODES,'finish command')
    return mode[3:].removesuffix('drawing').removesuffix('part')


def verify_delivery(data,mode):
    """Case-specific evidence on top of check_engineer.verify_product's process checks."""
    site=site_of(mode)
    channel=site in CHANNEL_SITES
    cross=site=='crosschannel'
    design,features=('plain-through',()) if channel else CASES[site]
    drawing=mode.endswith('drawing')
    trial=data.get('trial')
    flag=site+'FilesVerified'
    require(data.get('mode')==mode and isinstance(trial,dict) and data.get(flag) is True and
            data.get('inputPolicy')=='dedicated-win10' and data.get('moduleBeforeLoad') is False and
            data.get('closeMethod')=='WM_CLOSE' and data.get('detachedAt') and
            not any(k in data for k in ('inputChanged','beforeRegister','registerRequestedAt','registeredAt',
                                        'failedAt','deliveryBlocked','draftDiscard')),'finish installed session')
    require(not any(k.lower().startswith((*FINISH_SITES,'r3','arcslot','notch')) or
                    re.match(r'^(?:h|bm)\d',k,re.I) or k.lower().endswith('filesverified')
                    for k in data if k!=flag),'foreign finish receipt')
    for key in ('templateHash','probeHash'):
        require(isinstance(data.get(key),str) and re.fullmatch('[0-9A-F]{64}',data[key]) and int(data[key],16),key)
    for record,key in ((data,'runId'),(trial,'fixtureId')):
        require(isinstance(record.get(key),str) and re.fullmatch('[a-f0-9]{32}',record[key]) and int(record[key],16),key)
    require(data['runId']!=trial['fixtureId'],'run and fixture identity')
    require(trial.get('stage')=='passed' and trial.get('draftPair')=='saved' and
            trial.get('entryPoint')==('SLDDRW' if drawing else 'SLDPRT'),'finish menu and output')
    fields=dict(Geometry='verified',Design=design,DatumPrompt='verified',SavePrompt='verified',
                Reopened='4',Source='unchanged',ReviewButton='available',Formats='default',Delivery='SLDDRW+PDF')
    scale=trial.get(site+'WorkScale')
    require(isinstance(scale,str) and re.fullmatch(RATIO,scale),'finish sheet scale')
    marks='/'.join(word for word,_ in STOCK+features)
    for phase in ('Work','Saved'):
        fields.update({phase+k:v for k,v in dict(Views='4',Scale=scale,Marks=marks,
                                                  Section='A/1',References='verified').items()})
    if channel:
        fields['Reopened']='5' if cross else '4'
        require(trial.get('channelModel')==('P06' if cross else 'P05'),'channel specimen')
        for phase in ('Work','Saved'):
            values=dict(Views=fields['Reopened'],Section='A/4' if cross else 'A/2',
                        Marks='66/40/16/Ø4/8/20'+('/Ø6/33/8' if cross else ''),
                        SectionPlane='XY' if cross else 'XZ',Entry='X+/Y+' if cross else 'X+',
                        AreasMm2='540,540,540,540' if cross else '396,396',Cut='axis')
            fields.update({phase+k:v for k,v in values.items()})
    hashes={'partHash',site+'PdfSha256',site+'DrawingSha256'}
    if drawing:
        fields.update(Input='unchanged',Initial='1/0/0',KeptWidth='66',Repeat='unchanged')
        hashes.add(site+'InputSha256')
        require(trial.get(site+'OpenLock') in ('present','absent'),'finish drawing reopened')
        fields['OpenLock']=trial[site+'OpenLock']
    for key,value in fields.items():
        require(trial.get(site+key)==value,site+key)
    require(trial.get(site+'SheetMm') in SHEETS,'finish sheet')
    allowed={site+k for k in fields}|hashes|{site+'SheetMm','stage','draftPair','entryPoint','commandIds','fixtureId'}
    if channel:
        allowed.add('channelModel')
    require(set(trial)==allowed and isinstance(trial['commandIds'],str) and trial['commandIds']==data.get('commandIds'),
            'unexpected finish evidence')
    require(all(isinstance(trial.get(k),str) and re.fullmatch('[a-f0-9]{64}',trial[k])
                and int(trial[k],16) for k in hashes) and len({trial[k] for k in hashes})==len(hashes),
            'finish file digest')


def nominal(text):
    # Never join separate numbers or a detached degree sign.
    token=text.strip().replace(',','.').replace('−','-').replace('–','-').replace('—','-')
    if ':' in token or '-' in token or token.startswith('比'):
        token=re.sub(r'\s','',token)
    return re.sub(r'\.0+$','',token) if re.fullmatch(r'R?[0-9]+\.0+',token) else token


def check_span(word,box,lines,k):
    # The two long dimensions belong to different views. Their dimension
    # lines independently witness the primary and A-A scales.
    vertical=word=='40'
    l,t,r,b=box
    start,end,base=(t,b,r) if vertical else (l,r,b)
    spans=[]
    for (x,y),(X,Y) in lines:
        if vertical:
            x,y,X,Y=y,x,Y,X
        if (abs(y-Y)<.05 and min(x,X)<start<end<max(x,X) and abs(base-y)<3
                and abs(x+X-start-end)<4):
            spans.append((min(x,X),max(x,X),y))
    require(len(spans)==1 and abs((spans[0][1]-spans[0][0])*PT_MM-int(word)*k)<.1,
            'finish printed span '+word)
    return spans[0]


def check_corner(site,spans,lines,k,origin,axis,box,pens):
    """P03/P04. Recover the A-A YZ frame from both stock dimensions.
    Work in paper mm so chord tolerances never grow with view scale.
    """
    left,right,base_y=spans['16']
    top,bottom,base_x=spans['40']
    require((base_x<left or base_x>right) and (base_y<top or base_y>bottom),
            'finish section dimension placement')
    # X grows with Z. The vertical coordinate grows away from the Y=40 face.
    x0,sx=(left,1) if base_x<left else (right,-1)
    y0,sy=(top,1) if base_y<top else (bottom,-1)
    inner=site=='innerround'
    z,y,r,side=(21,15,5,-1) if inner else (10,6,6,1)
    radius=k*r
    centre=(x0+sx*z*k/PT_MM,y0+sy*(40-y)*k/PT_MM)
    def local(pt):
        return ((pt[0]-centre[0])*PT_MM*sx*side,(pt[1]-centre[1])*PT_MM*sy*side)
    strokes=[(local(a),local(b)) for a,b in lines]
    # From each tangent the material boundary continues in the negative
    # axis direction in this frame, mirrored for the shoulder fillet.
    def edges(a,b):
        return [i for i,(p,q) in enumerate(strokes)
                if any(math.dist(c,a)<.08 and math.dist(d,b)<.08 for c,d in ((p,q),(q,p)))]
    first=edges((radius,0),(radius,-(15 if inner else 34)*k))
    last=edges((0,radius),(-(7 if inner else 10)*k,radius))
    require(len(first)==len(last)==1,'finish radius tangent edges')
    # A section hatch can also connect two points of a convex arc.
    # Use the observed outline pen, never a fixed template line weight.
    if pens is not None:
        require(len(pens)==len(strokes) and pens[first[0]]>0 and
                abs(pens[first[0]]-pens[last[0]])<.001,'finish radius outline pen')

    def on_rim(a):
        return min(a)>=-.06 and abs(math.hypot(*a)-radius)<.07
    arcs=[]
    for i,(a,b) in enumerate(strokes):
        if pens is not None and abs(pens[i]-pens[first[0]])>=.001:
            continue
        if on_rim(a) and on_rim(b) and a!=b:
            arcs.append(tuple(sorted((a,b),key=lambda p:math.atan2(p[1],p[0]))))
    arcs.sort(key=lambda pair:math.atan2(pair[0][1],pair[0][0]))
    require(len(arcs)>=6 and math.dist(arcs[0][0],(radius,0))<.06 and
            math.dist(arcs[-1][1],(0,radius))<.06 and
            all(math.dist(a[1],b[0])<.005 for a,b in zip(arcs,arcs[1:])) and
            all(math.dist(a,b)<.32*radius and a[0]*b[1]>a[1]*b[0] for a,b in arcs),
            'finish missing or broken quarter arc')

    # Native radius leaders are radial at the arrow tip. Require the actual
    # triangular arrow, not just a hatch line pointing towards the centre.
    def arrow(tip,end):
        dx,dy=end[0]-tip[0],end[1]-tip[1]
        length=math.hypot(dx,dy)
        wings=[]
        for a,b in strokes:
            if math.dist(a,tip)>.03:
                a,b=b,a
            if math.dist(a,tip)>.03:
                continue
            x,y=b[0]-tip[0],b[1]-tip[1]
            u,v=(x*dx+y*dy)/length,(y*dx-x*dy)/length
            if 3.8<abs(u)<4.4 and .35<abs(v)<.65:
                wings.append((u,v,b))
        return (len(wings)==2 and abs(wings[0][0]-wings[1][0])<.1 and
                abs(wings[0][1]+wings[1][1])<.1 and len(edges(wings[0][2],wings[1][2]))==1)

    # Project the box midpoint onto its own baseline. Ascender / descender
    # offsets cancel, even for an angled label. A dangling short stroke must
    # not qualify as a full landing under the printed value.
    advance=sum((box[i]+box[i+2]-2*origin[i])*axis[i] for i in (0,1))*PT_MM
    require(advance>2.5,'finish radius text width')

    def under(a,b):
        ox,oy=local(origin)
        ux,uy=axis[0]*sx*side,axis[1]*sy*side
        def frame(pt):
            x,y=pt[0]-ox,pt[1]-oy
            return x*ux+y*uy,(y*ux-x*uy)*sx*sy
        (x,h),(u,j)=sorted((frame(a),frame(b)))
        return abs(h-1)<.18 and abs(j-1)<.18 and x<.2 and u>advance-.2

    found=0
    for a,b in strokes:
        if not on_rim(a):
            a,b=b,a
        if not on_rim(a) or min(a)<=.1 or math.dist(a,b)<3:
            continue
        if abs(a[0]*b[1]-a[1]*b[0])/math.dist(a,b)>.08 or not arrow(a,b):
            continue
        # A straight aligned line or a radial segment with one connected shelf.
        found+=int(under(a,b))
        found+=sum(under(c,d) for c,d in strokes if (c,d) not in ((a,b),(b,a))
                   and min(math.dist(c,b),math.dist(d,b))<.04)
    require(found==1,'finish radius arrow and leader')


def check_boss_symbol(lines,origin,axis):
    """Check the 4 mm vector Ø immediately preceding 24 in its own text frame."""
    ux,uy=axis
    def local(p):
        x,y=(p[0]-origin[0])*PT_MM,(p[1]-origin[1])*PT_MM
        return x*ux+y*uy,y*ux-x*uy
    # The slash and the entire closed ring must be on this baseline. Do
    # not count a nearby outline, a bare number or a text substitute.
    strokes=[]
    for a,b in lines:
        ends=local(a),local(b)
        if all(-7.5<x<.1 and abs(y+1.5)<2.3 for x,y in ends):
            strokes.append(ends)
    signs=glyphs(strokes,'P08')
    require(len(signs)==1 and signs[0][1]=='D' and abs(signs[0][0]+2.3)<.4,
            'P08 printed diameter sign before 24')


def check_print(words,lines,ratio,mode,sheet,width,height,origins=None,pens=None):
    """Words are (text, bbox, baseline direction), lengths in unrotated PDF points."""
    site=site_of(mode)
    require(isinstance(ratio,str) and re.fullmatch(RATIO,ratio),'finish native ratio')
    n,d=map(int,ratio.split(':'))
    require(sheet in SHEETS and abs(width*PT_MM-SHEETS[sheet])<.2 and abs(height*PT_MM-297)<.2,
            'finish sheet format')
    # Ignore frame indices only outside the 10 mm inner border. Ignore the
    # factory title block but verify its scale against the reopened sheet.
    margin=10/PT_MM
    title_top=height-66/PT_MM
    title_left=width-190/PT_MM if SHEETS[sheet]==420 else margin
    inside=[(i,nominal(text),box,axis) for i,(text,box,axis) in enumerate(words)
            if text.strip() and margin<box[0]<box[2]<width-margin and margin<box[1]<box[3]<height-margin]
    headers=[box for _,word,box,_ in inside if word=='比例']
    require(len(headers)==1 and headers[0][0]>=title_left and headers[0][1]>=title_top,
            'finish unique title scale header')
    left,_,right,bottom=headers[0]
    values=[word for _,word,(x,y,r,_),_ in inside if left<=(x+r)/2<=right and bottom<y<bottom+36]
    require(values==[ratio],'finish printed sheet ratio')
    body=[item for item in inside if item[2][2]<title_left or item[2][3]<title_top]
    names=Counter(word for _,word,_,_ in body)
    require(names['A']==2 and names['A-A']==1 and names[ratio]<=1,'finish section caption')
    labels=Counter()
    spans={}
    rounded=site in ('outerround','innerround')
    for i,word,box,(ux,uy) in body:
        require(abs(ux*ux+uy*uy-1)<1e-4,'finish baseline')
        if word in ('A','A-A',ratio):
            continue
        if site=='raisedboss' and word=='24':
            require(origins is not None and len(origins)==len(words),'P08 text origins')
            check_boss_symbol(lines,origins[i],(ux,uy))
            word,axis='Ø24','D'
        elif word.startswith('R'):
            axis='R'
        elif word.endswith('°'):
            axis='A'
        else:
            axis='H' if abs(uy)<1e-5 else 'V' if abs(ux)<1e-5 else '?'
        labels[word,axis]+=1
        if word in ('66','40') or (rounded and word=='16'):
            spans[word]=check_span(word,box,lines,n/d)
    require(labels==Counter(STOCK+CASES[site][1]),'finish printed dimensions or directions')
    if rounded:
        require(origins is not None and len(origins)==len(words),'finish radius text origins')
        i,axis,box=next((i,axis,box) for i,word,box,axis in body if word.startswith('R'))
        check_corner(site,spans,lines,n/d,origins[i],axis,box,pens)
    for (_,_,a,_),(_,_,b,_) in combinations(body,2):
        require(min(a[2],b[2])<=max(a[0],b[0]) or min(a[3],b[3])<=max(a[1],b[1]),
                'finish overlapping printed labels')
    return [i for i,_,_,_ in body]


def check_finish_pdf(raw,ratio,mode,sheet):
    import pymupdf
    with pymupdf.open(stream=raw,filetype='pdf') as doc:
        require(len(doc)==1,'finish single sheet')
        page=doc[0]
        require(page.rotation==0 and page.cropbox==page.mediabox,'finish original sheet')
        flags=pymupdf.TEXTFLAGS_TEXT|pymupdf.TEXT_INHIBIT_SPACES
        spans=[(s,line['dir']) for block in page.get_text('dict',flags=flags)['blocks']
               for line in block.get('lines',[]) for s in line['spans']]
        words=[(s['text'],s['bbox'],axis) for s,axis in spans]
        strokes=[]
        for path in page.get_drawings():
            if path['type'] not in ('s','fs'):
                continue
            for op,*points in path['items']:
                require(op=='l','unverified finish PDF stroke')
                strokes.append((*points,path['width']))
        body=check_print(words,[(a,b) for a,b,_ in strokes],ratio,mode,sheet,page.rect.width,page.rect.height,
                         [s['origin'] for s,_ in spans],[width for _,_,width in strokes])
        # Use each run's own orientation. Font metrics include whitespace above 66
        # and below the baseline. Clip strokes including their full pen width
        # against the outermost antialiased pixels on both sides of the text.
        for i in body:
            span,axis=spans[i]
            quad=pymupdf.recover_quad(axis,span)
            left,right,below,above=ink_extents(page,quad,span['origin'],axis,
                                              split_diameter=site_of(mode)=='raisedboss')
            origin=tuple(x+left*u for x,u in zip(span['origin'],axis))
            require(not any(crosses_label(a,b,origin,axis,right-left,above,below,pen)
                            for a,b,pen in strokes),'finish line crossing '+span['text'])
