"""BM-02. Audit the installed part and drawing commands and original exports."""
from hashlib import sha256
from io import BytesIO
import json
from math import dist
import os
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory

from check_drawing import require
from check_h13_leaders import side
from check_installed_h07 import SHEETS, STEM, check_page
from check_slots import segments
from h13_callouts import glyphs
from h13_threads import pdf_words
from offline_host import host_alias

ROOT=Path(__file__).resolve().parents[1]
MODE='engbm02part'
TAP_MODE='engbm02tappart'
DRAWING='engbm02drawing'
TAP_DRAWING='engbm02tapdrawing'
SUPPRESSED=('engbm02suppressedpart','engbm02suppresseddrawing')
LH=('engbm02lhpart','engbm02lhdrawing')
FINE=('engbm02finepart','engbm02finedrawing')
DEPTH=('engbm02depthpart','engbm02depthdrawing')
THIN=('engbm02thinpart','engbm02thindrawing')
COMPOUND=('engbm02compoundpart','engbm02compounddrawing')
DRAWINGS=(DRAWING,TAP_DRAWING,SUPPRESSED[1],LH[1],FINE[1],DEPTH[1],THIN[1],COMPOUND[1])
TAPPED=(TAP_MODE,TAP_DRAWING,*LH,*FINE,*DEPTH,*THIN,*COMPOUND)
MODES=(MODE,TAP_MODE,LH[0],FINE[0],DEPTH[0],THIN[0],COMPOUND[0],SUPPRESSED[0],*DRAWINGS)
FILES={'demo.SLDPRT':'partHash',STEM+'.SLDDRW':'bm02DrawingSha256',STEM+'.pdf':'bm02PdfSha256'}
BY_MODE={mode:({**FILES,'demo.SLDDRW':'bm02InputSha256'} if mode in DRAWINGS else FILES) for mode in MODES}
SITES=((35,30,5),(90,30,6.8))
TAPS=('M6','M8')


def case_id(mode):
    if mode in COMPOUND:
        return 'TC-TAP-04'
    if mode in THIN:
        return 'TC-TAP-03'
    if mode in DEPTH:
        return 'TC-TAP-02'
    if mode in LH or mode in FINE:
        return 'TC-TAP-05'
    return 'TC-ERR-03' if mode in SUPPRESSED else 'TC-ERR-01'


def designations(mode):
    if mode in COMPOUND:
        return ('M6:C1X45','M6:CB10Z5')
    if mode in DEPTH:
        return ('M8','M8:Z16/D6.8:Z20/TIP118')
    if mode in FINE:
        return ('M10X1.25','M12X1.5')
    return ('M10-LH','M8') if mode in LH else TAPS


def sites(mode):
    if mode in COMPOUND:
        return ((35,30,7),(90,30,10))
    if mode in DEPTH:
        return ((35,30,6.8),(90,30,6.8))
    if mode in FINE:
        return ((35,30,8.8),(90,30,10.5))
    return ((35,30,8.5),SITES[1]) if mode in LH else SITES


def verify_delivery(data,mode=MODE):
    trial=data['trial']
    require(mode in MODES and mode==data.get('mode') and data.get('bm02FilesVerified') is True and
            data.get('closeMethod')=='WM_CLOSE' and data.get('moduleBeforeLoad') is False and
            data.get('detachedAt') and data.get('inputPolicy')=='dedicated-win10' and
            not any(k in data for k in ('inputChanged','beforeRegister','registerRequestedAt',
                                        'registeredAt','failedAt')),'installed BM-02 session')
    require(not any(re.match(r'(?:h|bm)[0-9]{2}',k,re.I) and not k.startswith('bm02')
                    for row in (data,trial) for k in row),'foreign bore evidence')
    require(not any(re.match(r'bm02(Dwg|Dxf|Preview|Auxiliary|'
                             r'Discard|Pilot|Blockers|Mismatch|Check|Cut|Section)|draftDiscard|deliveryBlocked',k,re.I)
                    for k in trial),'unexpected drawing, diagnostic or blocked evidence')
    for key in ('templateHash','probeHash'):
        require(isinstance(data.get(key),str) and re.fullmatch('[0-9A-F]{64}',data[key]),key)
    for row,key in ((data,'runId'),(trial,'fixtureId')):
        require(isinstance(row.get(key),str) and re.fullmatch('[0-9a-f]{32}',row[key]),key)
    require(data['runId']!=trial['fixtureId'],'run and fixture identity')
    if mode in SUPPRESSED:
        require(trial.get('bm02Suppressed')=='170/90/12','BM-02 suppression proof')
    else:
        require('bm02Suppressed' not in trial,'BM-02 unexpected suppression')
    drawing=mode in DRAWINGS
    tapped=mode in TAPPED
    if drawing:
        for key,value in dict(bm02Initial='4/0/0',bm02KeptX='0,35,90',bm02Input='unchanged',
                              bm02Repeat='unchanged').items():
            require(trial.get(key)==value,key)
        if 'bm02OpenLock' in trial:
            require(trial['bm02OpenLock'] in ('absent','present'),'BM-02 source lock observation')
    else:
        require(not any(re.match(r'bm02(Input|Initial|KeptX|Repeat|OpenLock)',key,re.I)
                        for key in trial),'BM-02 drawing evidence on part command')
    depth=mode in DEPTH
    if mode not in THIN:
        require('bm02ThinWizard' not in trial and 'bm02ThinInput' not in trial and
                'bm02ThinThreadMm' not in trial,'BM-02 unexpected thin plate evidence')
    if mode in COMPOUND:
        bound='tap-compound-2'
        # Match the installed upgrade preflight. A retained work file or a
        # successful cleanup after a failed export cannot prove delivery.
        expected={'stage','commandIds','fixtureId','entryPoint','draftPair',*BY_MODE[mode].values()}
        expected.update('bm02'+k for k in ('Bound','Source','Reopened','ReviewButton','DatumPrompt',
                        'SavePrompt','Formats','Delivery','Rim','SheetMm','TapDesign'))
        if drawing:
            expected.update(('bm02Initial','bm02KeptX','bm02Input','bm02Repeat','bm02OpenLock'))
        expected.update(prefix+k for prefix in ('bm02Work','bm02Saved') for k in (
            'X','Y','Widths','Thickness','XOverrides','YOverrides','XRefs','YRefs','Views','Sections',
            'Face','Marks','References','Printed0','Printed1','Remaining','Segments','Threads'))
        require(set(trial)==expected and {k for k in data if k.lower().startswith('bm02')}=={'bm02FilesVerified'},
                'TC-TAP-04 unexpected or incomplete delivery evidence')
        require(trial.get('bm02SheetMm')=='420x297','TC-TAP-04 stock sheet')
        require(trial.get('bm02TapDesign')=='M6x1-6H:14/M6x1-6H:10','TC-TAP-04 effective thread lengths')
    elif depth:
        bound='tap-depth-2'
        require(trial.get('bm02SheetMm')=='420x297' and
                trial.get('bm02TapDesign')=='M8x1.25-6H:25/M8x1.25-6H:16','TC-TAP-02 stock or thread depth')
    elif mode in THIN:
        bound='tap-through-2'
        require(trial.get('bm02ThinInput')=='M8:blind:15/15' and
                trial.get('bm02ThinThreadMm') in ('10','9.999999999999998','10.000000000000002') and
                trial.get('bm02ThinWizard')=='M8:blind:10/15' and
                trial.get('bm02TapDesign')=='M6x1-6H:10/M8x1.25-6H:10',
                'TC-TAP-03 expected blind Wizard and full-thickness design')
    elif mode in FINE:
        bound='tap-fine-through-2'
        require(trial.get('bm02TapDesign')=='M10x1.25-6H:15/M12x1.5-6H:15','TC-TAP-05 bound fine pitch')
    elif mode in LH:
        bound='tap-lh-through-2'
        require(trial.get('bm02TapDesign')=='M10x1.5-6H-LH:15/M8x1.25-6H-RH:15','TC-TAP-05 bound thread hands')
    elif tapped:
        bound='tap-through-2'
        require(trial.get('bm02TapDesign')=='M6x1-6H:15/M8x1.25-6H:15','BM-02 bound tap design')
    else:
        bound='plain-through-2'
        require('bm02TapDesign' not in trial,'BM-02 unexpected tap design')
    rim='/'.join(','.join(map(str,site)) for site in sites(mode))
    for key,value in dict(entryPoint='SLDDRW' if drawing else 'SLDPRT',draftPair='saved',
                          bm02Bound=bound,
                          bm02Source='unchanged',bm02Reopened='4' if depth else '3',bm02ReviewButton='available',
                          bm02DatumPrompt='verified',bm02SavePrompt='verified',bm02Formats='default',
                          bm02Delivery='SLDDRW+PDF',bm02Rim=rim).items():
        require(trial.get(key)==value,key)
    require(trial.get('bm02SheetMm') in SHEETS,'BM-02 sheet')
    for prefix in ('bm02Work','bm02Saved'):
        require({k for k in trial if k.lower().startswith((prefix+'Printed').lower())}==
                {prefix+'Printed0',prefix+'Printed1'},prefix+'Printed count')
        for key,value in dict(X='0,35,90',Y='0,30,150',Widths='250',Thickness='25' if depth else '10' if mode in THIN else '15',
                              XOverrides='0',YOverrides='0',Views='4' if depth else '3',
                              Sections='1' if depth else '0',
                              Face='both/front' if depth else 'front/front' if mode in COMPOUND else 'both',
                              Marks=','.join(designations(mode)) if tapped else 'D5:THRU,D6.8:THRU',
                              References='verified',Remaining='0/2.957074' if depth else '0/0',
                              Segments='1/2' if depth else '2/2' if mode in COMPOUND else '1/1',
                              Threads='2' if tapped else '0').items():
            require(trial.get(prefix+key)==value,prefix+key)
        for index,diameter in enumerate((r'5(?:\.0+)?',r'6\.80*')):
            key=prefix+'Printed'+str(index)
            raw=trial.get(key)
            expected=re.escape(designations(mode)[index]) if tapped else '<MOD-DIAM>'+diameter+'(?:完全)?贯穿'
            require(isinstance(raw,str) and re.fullmatch(expected,raw)
                    and raw==trial.get('bm02WorkPrinted'+str(index)),key)
        for axis in ('XRefs','YRefs'):
            refs=trial.get(prefix+axis)
            if mode in COMPOUND:
                require(refs=='E/E+E/E+E','TC-TAP-04 '+prefix+axis)
            require(isinstance(refs,str) and len(refs.split('/'))==3 and
                    all(re.fullmatch(r'[ES](?:\+[ES])*',ref) and 'E' in ref for ref in refs.split('/')),
                    prefix+axis)
    keys=set(BY_MODE[mode].values())
    require({k for k in trial if k.lower().endswith(('sha256','hash'))}==keys,'BM-02 file receipts')
    hashes=[trial[k] for k in keys]
    require(all(isinstance(h,str) and re.fullmatch('[0-9a-f]{64}',h) for h in hashes)
            and len(set(hashes))==len(hashes),'distinct BM-02 source and delivery hashes')


def _front(lines):
    # Detect the projected stock independently of the page origin and scale.
    horizontal=[sorted((a,b)) for a,b in lines if abs(a[1]-b[1])<.05 and abs(a[0]-b[0])>40]
    vertical=[sorted((a,b),key=lambda p:p[1]) for a,b in lines if abs(a[0]-b[0])<.05]
    fronts=[]
    for left,right in horizontal:
        scale=(right[0]-left[0])/250
        top=[(p[0],p[1]-150*scale) for p in (left,right)]
        if all(any(dist(a,t)<.2 and dist(b,p)<.2 for a,b in vertical)
               for t,p in zip(top,(left,right))) and any(
                   dist(a,top[0])<.2 and dist(b,top[1])<.2 for a,b in horizontal):
            fronts.append((left,scale))
    require(len(fronts)==1,'BM-02 missing or ambiguous front outline')
    return fronts[0]


def _plain_row(lines,words,elbow,diameter):
    shelves=[sorted((a,b)) for a,b in lines if abs(a[1]-b[1])<.05 and abs(a[0]-b[0])>10
             and min(dist(elbow,a),dist(elbow,b))<.1]
    require(len(shelves)==1,'BM-02 missing or repeated shelf')
    (left,y),(right,_)=shelves[0]
    tokens=[]
    for text,(x0,y0,x1,y1) in words:
        dy=(y0+y1)/2-y
        if left<=(x0+x1)/2<=right and -5<=dy<5:
            require(abs(dy+2.5)<1,'BM-02 displaced or second row')
            tokens.append((x0,text))
    # The factory 4 mm style draws the diameter sign as a slash and a
    # closed vector ring. A numeric token or a textual look-alike cannot pass.
    strokes=[(a,b) for a,b in lines if all(left-.15<=x<=right+.15 and abs(v-y+2.5)<2.3
                                          for x,v in (a,b))]
    marks=glyphs(strokes,'BM-02')
    require(len(marks)==1 and marks[0][1]=='D' and all(x>marks[0][0] for x,_ in tokens),
            'BM-02 expected a single diameter glyph before its value')
    text=''.join(t for _,t in sorted(tokens)).replace('完全贯穿','贯穿')
    number=r'5(?:\.0+)?' if diameter==5 else r'6\.80*'
    require(re.fullmatch(number+'贯穿',text),'BM-02 wrong printed diameter or extent')


def _touches(a,b,left,right,top,bottom):
    # Separating axes are x, y and the normal to the segment.
    if (max(a[0],b[0])<left or min(a[0],b[0])>right or
            max(a[1],b[1])<top or min(a[1],b[1])>bottom):
        return False
    signs=[side(a,b,(x,y)) for x in (left,right) for y in (top,bottom)]
    return min(signs)<=0<=max(signs)


def _tap_row(lines,words,leader,designation):
    # Factory lettering is 4 mm high. M6 and M8 are only two characters
    # wide, on a shorter shelf than a diameter followed by 贯穿.
    elbow=leader[1]
    shelves=[sorted((a,b)) for a,b in lines if abs(a[1]-b[1])<.05 and abs(a[0]-b[0])>3
             and min(dist(elbow,a),dist(elbow,b))<.1]
    require(len(shelves)==1,'BM-02 missing or repeated tap shelf')
    (left,y),(right,_)=shelves[0]
    tokens=[]
    for index,(text,(x0,y0,x1,y1)) in enumerate(words):
        if x1<=left-.3 or x0>=right+.3 or y1<=y-5 or (y0>y and (y0+y1)/2>=y+5):
            continue
        require(left-.3<=x0<x1<=right+.3 and abs((y0+y1)/2-y+2.5)<1,
                'BM-02 tap displaced, obscured or second row')
        tokens.append((x0,x1,text,index))
    tokens.sort()
    label=''.join(t for _,_,t,_ in tokens).replace('x','X').replace('×','X')
    require(label==designation and
            all(a[1]<=b[0]+.1 for a,b in zip(tokens,tokens[1:])),'BM-02 wrong tap designation')
    for a,b in lines:
        if sorted((a,b))==shelves[0] or (a,b)==leader or (b,a)==leader:
            continue
        # A stock line below the shelf need not cross the label. Still
        # reject an unexpected vector symbol in the unused second row.
        lower=all(left-.15<=x<=right+.15 and y<=v<y+5 for x,v in (a,b))
        require(not lower and not _touches(a,b,left,right,y-5,y+.1),
                'BM-02 tap interference or extra symbol')
    return {index for _,_,_,index in tokens}


def _thin_side(lines,words,left,bottom,scale):
    # Measure both faces independently of the 10 mm label. The Wizard
    # settings belong to the model only, never to the printed dimensions.
    right,top=left+250*scale,bottom-150*scale
    walls=sorted(a[0] for p,q in lines for a,b in [sorted((p,q),key=lambda v:v[1])]
                 if a[0]>right+5 and abs(a[0]-b[0])<.05 and
                 abs(a[1]-top)<.15 and abs(b[1]-bottom)<.15)
    require(len(walls)==2 and abs(walls[1]-walls[0]-10*scale)<.1,'TC-TAP-03 side view thickness')
    for y in (top,bottom):
        require(sum(dist(a,(walls[0],y))<.13 and dist(b,(walls[1],y))<.13
                    for p,q in lines for a,b in [sorted((p,q))])==1,'TC-TAP-03 missing side edge')
    centres=[(text,(x+r)/2,(y+b)/2) for text,(x,y,r,b) in words]
    require(sum(t=='10' and abs(x-sum(walls)/2)<3 and 3<top-y<45 for t,x,y in centres)==1,
            'TC-TAP-03 side dimension')
    require(not any(re.search(r'(?<![0-9.,])(?:15|19)(?![0-9])|THRU|THROUGH|[LR]H|钻尖|[↧↓]',t,re.I)
                    for t,_,_ in centres),'TC-TAP-03 unexpected depth or qualifier')


def check_callouts(lines,words,mode=MODE):
    require(mode in MODES,'BM-02 mode')
    text=''.join(w for w,_ in words)
    # Reading order can put a coordinate immediately after a tap in the
    # extracted text. Verify the actual digits by position at each shelf.
    taps=re.findall(r'[MＭ]\s*\d',text,re.I)
    if mode in COMPOUND:
        require(len(re.findall('[MＭ]',text,re.I))==2 and text.count('°')==1 and
                len(re.findall('[×xX]',text))==1 and not re.search(
            r'贯|穿|深|6H|沉头|锪锥|反面|THRU|THROUGH|[LR]H|钻尖|[左右]旋|[⌵⌴Ø⌀↧]',text,re.I),
            'TC-TAP-04 missing or redundant tap text')
    elif mode in TAPPED:
        # Each fine pitch must also appear on its own shelf in reading order.
        # Count separators independently to reject stray or repeated pitches.
        require(len(re.findall('[MＭ]',text,re.I))==2 and not re.search(r'贯|穿|深|6H',text,re.I) and
                len(re.findall('[×xX]',text))==(2 if mode in FINE else 0),
                'BM-02 missing or redundant tap text')
    else:
        require(not taps and text.count('穿')==2,'BM-02 unexpected plain hole text')
    require(not re.search(
        r'螺纹|底孔|攻丝|配合|销孔|盲孔|剖[面视]|([A-Z])\s*[-–—−]\s*\1',text,re.I),
        'BM-02 incorrect semantics, callout count or section')
    (left,bottom),scale=_front(lines)
    leaders=[]
    tap_words=set()
    compound_errors=[]
    for index,(x,y,d) in enumerate(sites(mode)):
        centre=(left+x*scale,bottom-y*scale)
        hits=[]
        for a,b in lines:
            length=dist(a,b)
            if length<=5 or abs(a[0]-b[0])<.05 or abs(a[1]-b[1])<.05:
                continue
            if dist(a,centre)>dist(b,centre):
                a,b=b,a
            if (abs(dist(a,centre)-d*scale/2)<.2 and abs(side(a,b,centre))/length<.2 and
                    (a[0]-centre[0])*(b[0]-a[0])+(a[1]-centre[1])*(b[1]-a[1])>0):
                hits.append((a,b))
        require(len(hits)==1,'BM-02 missing or repeated leader at X='+str(x))
        if mode in FINE:
            # At 1:2 an 8.5 mm LH rim and the 8.8 mm fine rim differ by
            # only 0.075 mm in projected radius. Check the unique tip again.
            require(abs(dist(hits[0][0],centre)-d*scale/2)<min(.05,.12*scale),
                    'BM-02 wrong fine tap rim at X='+str(x))
        if mode in COMPOUND:
            from compound_pdf import check_site
            try:
                tap_words.update(check_site(lines,words,hits[0],centre,scale,x,d))
            except ValueError as exc:
                # Collect both sites for a single review of the exported file.
                # Never continue into sheet acceptance with a partial inventory.
                compound_errors.append(str(exc))
        elif mode in TAPPED:
            tap_words.update(_tap_row(lines,words,hits[0],designations(mode)[index]))
        else:
            _plain_row(lines,words,hits[0][1],d)
        leaders.append(hits[0])
    if compound_errors:
        raise ValueError('\n'.join(compound_errors))
    if mode in FINE:
        # A detached pitch or pilot elsewhere on the page is still an
        # extra annotation. Ignore the two already verified shelves.
        outside=''.join(t for i,(t,_) in enumerate(words) if i not in tap_words)
        require(not re.search(r'[LR]H|[左右]旋|THRU|THROUGH|[45678][GH]|1[.,]\d|8[.,]8|10[.,]5',outside,re.I),
                'BM-02 unexpected fine thread qualifier')
    # Use the original vertical witness spans, including the datum at
    # X=0. A leader can miss the other leader yet cut two ordinates.
    for x in (0,35,90):
        px=left+x*scale
        witness=[sorted((a[1],b[1])) for a,b in lines if abs(a[0]-px)<.1 and abs(b[0]-px)<.1
                 and min(a[1],b[1])<=bottom+.1 and max(a[1],b[1])>bottom+3]
        require(len(witness)==1,'BM-02 ambiguous X witness at '+str(x))
        top,end=witness[0]
        for u,v in leaders:
            require(not _touches(u,v,px-.1,px+.1,top,end),
                    'BM-02 leader crosses X witness at '+str(x))
    (a,b),(c,d)=leaders
    require(not (side(a,b,c)*side(a,b,d)<0 and side(c,d,a)*side(c,d,b)<0),'BM-02 crossed leaders')
    if mode in THIN:
        _thin_side(lines,words,left,bottom,scale)
    if mode in COMPOUND:
        from compound_pdf import check_dimensions
        check_dimensions(lines,words,tap_words,left,bottom,scale)


def check_pdf(raw,mode=MODE):
    if mode in DEPTH:
        from bm02_depth_pdf import check_depth_pdf
        return check_depth_pdf(raw)
    svg=subprocess.run(['pdftocairo','-svg','-','-'],input=raw,stdout=subprocess.PIPE,
                       check=True,timeout=30).stdout
    check_callouts(list(segments(BytesIO(svg))),pdf_words(raw),mode)


def check_files(root,trial,mode=MODE):
    output=root/'demo-复核'
    expected={Path(name).parts[0] for name in BY_MODE[mode]}
    require(not root.is_symlink() and root.is_dir() and not output.is_symlink() and output.is_dir()
            and {p.name for p in root.iterdir()}==expected
            and {p.name for p in output.iterdir()}=={'demo-复核.SLDDRW','demo-复核.pdf'},
            'BM-02 archive layout')
    for name,key in BY_MODE[mode].items():
        path=root/name
        require(not path.is_symlink() and path.is_file() and path.stat().st_size>0 and
                sha256(path.read_bytes()).hexdigest()==trial[key],key)


def _features(data):
    # Test evidence derived from the checked installed receipt, never injected
    # into the part, the drawing, the PDF or the product's own export folder.
    t=data['trial']
    width=float(t['bm02SavedWidths'])
    height=float(t['bm02SavedY'].split(',')[-1])
    thickness=float(t['bm02SavedThickness'])
    rows=[]
    for rim,remaining in zip(t['bm02Rim'].split('/'),t['bm02SavedRemaining'].split('/')):
        x,y,d=map(float,rim.split(','))
        thread=None
        if data['mode'] in TAPPED:
            # Carry the controller's checked design binding into the inventory.
            # Never look up intent from the measured pilot diameter.
            size,detail=t['bm02TapDesign'].split('/')[len(rows)].split('x')
            spec,depth=detail.split(':')
            pitch,grade,*hand=spec.split('-')
            thread=dict(designation=size,pitch=float(pitch),tolerance=grade,depth=float(depth))
            if data['mode'] in FINE:
                thread.update(designation=size+'X'+pitch)
            if data['mode'] in LH:
                thread.update(hand=hand[0],designation=size+('-LH' if hand[0]=='LH' else ''))
        blind=data['mode'] in DEPTH and x==90
        geometry=dict(x=x,y=y,diameter=d,depth=thickness,through=not blind,remaining=float(remaining))
        if data['mode'] in COMPOUND:
            # The leader edge is the outer rim. The Ø5 pilot is checked
            # independently on the original PDF before creating this file.
            entry=dict(type='chamfer' if x==35 else 'protective-counterbore',
                       diameter=d,depth=thickness-thread['depth'])
            if x==35:
                entry['angle']=float(t['bm02SavedPrinted0'].split('X')[1])
            geometry.update(diameter=5,entry=entry)
        if blind:
            # Keep the bottom of the cylindrical wall distinct from the drill apex.
            dims=t['bm02SavedPrinted1'].split('/')
            geometry.update(depth=float(dims[1].split(':Z')[1]),tipAngle=float(dims[2][3:]),
                            fullDepth=round(thickness-float(remaining),6))
        rows.append(dict(type='blind-hole' if blind else 'through-hole',geometry=geometry,
                         semantic='thread' if thread else 'plain',
                         view='front',thread=thread))
    inventory=dict(case=case_id(data['mode']),part='BM-02',units='mm',stock=[width,height,thickness],
                runId=data['runId'],fixtureId=t['fixtureId'],revision=data['revision'],
                engineerHash=data['engineerHash'],probeHash=data['probeHash'],templateHash=data['templateHash'],
                files={name:t[key] for name,key in BY_MODE[data['mode']].items()},features=rows)
    if data['mode'] in SUPPRESSED:
        x,y,d=map(float,t['bm02Suppressed'].split('/'))
        inventory.update(suppressed=[dict(x=x,y=y,diameter=d)])
    if data['mode'] in THIN:
        inventory['requestedAtX90']=t['bm02ThinInput']
        inventory['wizardAtX90']=t['bm02ThinWizard']
    return inventory


def audit(stage,out,fetch=False,mode=MODE):
    from check_engineer import verify_product
    require(mode in MODES and out.name==mode and host_alias()=='win10','installed Win10 BM-02 mode')
    raw=(out/'result.json').read_bytes()
    data=json.loads(raw)
    verify_product(data,mode,sha256((stage/'SWPlateAssistant.dll').read_bytes()).hexdigest().upper())
    require(data['templateHash']==sha256((stage/'templates.json').read_bytes()).hexdigest().upper(),
            'factory template mismatch')
    folder=Path('reports/runs')/(mode+'-'+data['runId'])
    markers=[s for s in (out/'controller.log').read_text().splitlines() if s.startswith('Trial evidence:')]
    require(markers==['Trial evidence: '+str(folder)] and (ROOT/folder/'output.log').read_bytes()==raw,
            'BM-02 run evidence')
    trial=data['trial']
    fixture=trial['fixtureId']
    dest=out/fixture
    manifest=out/'features.json'
    if fetch:
        require(not os.path.lexists(dest) and not os.path.lexists(manifest),'existing BM-02 evidence')
        with TemporaryDirectory(dir=out) as tmp:
            root=Path(tmp)/fixture
            (root/'demo-复核').mkdir(parents=True)
            for name in BY_MODE[mode]:
                subprocess.run(['scp','-q','-oBatchMode=yes','-oConnectTimeout=8',
                                f'win10:AppData/Local/SWOffline/fixtures/{fixture}/{name}',root/name],
                               check=True,timeout=90)
            check_files(root,trial,mode)
            root.rename(dest)
    else:
        check_files(dest,trial,mode)
    pdf=(dest/(STEM+'.pdf')).read_bytes()
    require(sha256(pdf).hexdigest()==trial['bm02PdfSha256'],'BM-02 PDF changed')
    check_page(subprocess.check_output(['pdfinfo','-'],input=pdf,env=dict(os.environ,LC_ALL='C'),
                                       timeout=15).decode(errors='replace'),trial['bm02SheetMm'])
    check_pdf(pdf,mode)
    expected=(json.dumps(_features(data),ensure_ascii=False,indent=2)+'\n').encode()
    if os.path.lexists(manifest):
        require(not manifest.is_symlink() and manifest.is_file() and manifest.read_bytes()==expected,
                'BM-02 inconsistent feature inventory')
    else:
        with manifest.open('xb') as stream:
            stream.write(expected)
    return dest


if __name__=='__main__':
    import argparse
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stage',type=Path)
    parser.add_argument('out',type=Path)
    parser.add_argument('--fetch',action='store_true')
    parser.add_argument('--mode',choices=MODES,default=MODE)
    args=parser.parse_args()
    case=case_id(args.mode)
    print('BM-02',case,'original files and printed callouts checked:',audit(args.stage,args.out,args.fetch,args.mode))
    print('Host inventory:',args.out/'features.json')
    print('Visual review and physical print acceptance pending.')
