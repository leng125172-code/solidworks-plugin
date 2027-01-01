"""TC-SLOT-02 installed menu receipts. Printed labels are not print acceptance."""
import re
from check_drawing import require


def verify_delivery(data,mode):
    require(mode in ('engarcslotpart','engarcslotdrawing') and data.get('mode')==mode,'arc slot command')
    trial=data['trial']
    require(data.get('arcslotFilesVerified') is True and data.get('inputPolicy')=='dedicated-win10' and
            data.get('moduleBeforeLoad') is False and data.get('closeMethod')=='WM_CLOSE' and data.get('detachedAt') and
            not any(k in data for k in ('inputChanged','beforeRegister','registerRequestedAt','registeredAt','failedAt')),
            'arc slot installed session')
    require(not any(re.match(r'^(?:h|bm)\d',k,re.I) for record in (data,trial) for k in record),'foreign receipt')
    for key in ('templateHash','probeHash'):
        require(isinstance(data.get(key),str) and re.fullmatch('[0-9A-F]{64}',data[key]),key)
    for record,key in ((data,'runId'),(trial,'fixtureId')):
        require(isinstance(record.get(key),str) and re.fullmatch('[a-f0-9]{32}',record[key]),key)
    require(data['runId']!=trial['fixtureId'],'run and fixture identity')
    drawing=mode.endswith('drawing')
    require(trial.get('stage')=='passed' and trial.get('draftPair')=='saved' and
            trial.get('entryPoint')==('SLDDRW' if drawing else 'SLDPRT'),'arc slot menu and output')
    fields=dict(DatumPrompt='verified',SavePrompt='verified',Reopened='3',Source='unchanged',
                ReviewButton='available',Formats='default',Delivery='SLDDRW+PDF')
    for phase in ('Work','Saved'):
        fields.update({phase+k:v for k,v in dict(Views='3',X='0,75',Y='0,40,60',Marks='R40/8/110/330/Through',
                                                  References='verified').items()})
    hashes=['partHash','arcslotPdfSha256','arcslotDrawingSha256']
    if drawing:
        fields.update(Input='unchanged',Initial='3/0/0',KeptX='0,75',Repeat='unchanged')
        hashes.append('arcslotInputSha256')
        require(trial.get('arcslotOpenLock') in ('present','absent'),'drawing reopened')
    for key,value in fields.items():
        require(trial.get('arcslot'+key)==value,'arcslot'+key)
    require(trial.get('arcslotSheetMm') in ('210x297','420x297'),'arc slot sheet')
    allowed={'arcslot'+k for k in fields}|set(hashes)|{'arcslotSheetMm'}
    if drawing:
        allowed.add('arcslotOpenLock')
    require(not any((k.lower().startswith('arcslot') and k not in allowed) or k in ('deliveryBlocked','draftDiscard')
                    for k in trial),'unexpected arc slot evidence')
    require(all(isinstance(trial.get(k),str) and re.fullmatch('[a-f0-9]{64}',trial[k]) for k in hashes)
            and len({trial[k] for k in hashes})==len(hashes),'arc slot file digest')


def check_words(words):
    # Require the actual linked dimensions on the exported sheet. Accept adjacent
    # separate PDF words only along the same local text line (including rotated text).
    def nearby(a,b):
        ax,ay,bx,by=a
        cx,cy,dx,dy=b
        return ((abs((ax+bx-cx-dx)/2)<1 and max(ay,cy)-min(by,dy)<2.5) or
                (abs((ay+by-cy-dy)/2)<1 and max(ax,cx)-min(bx,dx)<2.5))
    tokens=[(re.sub(r'\s','',s).replace(',','.'),box) for s,box in words]
    consumed=set()
    for expression in (r'R40(?:\.0+)?',r'110(?:\.0+)?°',r'8(?:\.0+)?贯穿'):
        hits=set()
        for i,(token,box) in enumerate(tokens):
            if re.fullmatch(expression,token):
                hits.add((i,))
            if i+1<len(tokens) and nearby(box,tokens[i+1][1]) and re.fullmatch(expression,token+tokens[i+1][0]):
                hits.add((i,i+1))
        require(len(hits)==1,'printed arc slot '+expression)
        consumed.update(next(iter(hits)))
    # InspectArcSlot verifies 10 main-view and 1 side-view dimensions. The
    # five ordinates and three stock sizes must survive PDF export too. A
    # split radius ("R", "40") cannot also satisfy the Y=40 ordinate.
    remaining=[token for i,(token,_) in enumerate(tokens) if i not in consumed]
    for value,count in (('0',2),('75',1),('40',1),('60',1),('160',1),('120',1),('15',1)):
        matches=sum(1 for token in remaining if re.fullmatch(value+r'(?:\.0+)?',token))
        require(matches>=count,'printed arc slot dimension '+value)
    require(not re.search(r'([A-Z])\s*[-–—−]\s*\1',' '.join(t for t,_ in tokens)),'arc slot section caption')


def crosses_label(a,b,origin,direction,width,above,below,pen):
    """Clip a sheet segment to the rotated glyph strip, in PDF points."""
    ux,uy=direction
    def local(point):
        x,y=point[0]-origin[0],point[1]-origin[1]
        return x*ux+y*uy,y*ux-x*uy
    lo,hi=0.,1.
    for start,stop,left,right in zip(local(a),local(b),(0,-above),(width,below)):
        left-=pen/2
        right+=pen/2
        if abs(start-stop)<1e-9:
            if not left<=start<=right:
                return False
            continue
        t=(left-start)/(stop-start)
        s=(right-start)/(stop-start)
        lo,hi=max(lo,min(t,s)),min(hi,max(t,s))
        if lo>hi:
            return False
    return True


def ink_bounds(page,quad,origin,direction):
    return ink_extents(page,quad,origin,direction)[:3]


def text_layer(content,*,split_diameter=False):
    """Extract native text, preserving text-state inheritance between runs."""
    text,sep,tail=content.partition(b'ET')
    count=content.count(b'BT')
    require(sep and content.startswith(b'BT') and count==content.count(b'ET') and
            (count==1 or (split_diameter and count==2)), 'native PDF text stream')
    if count==1:
        require(b'BT' not in tail,'native PDF text order')
        return text+sep
    # SW 29.5.1 interrupts the text with a stroked Ø. Accept only the
    # isolated translation and line path, never clipping or a leaked transform.
    gap,begin,rest=tail.partition(b'BT')
    second,end,_=rest.partition(b'ET')
    require(begin and end and b'BT' not in text[2:],'diameter PDF text order')
    number=rb'-?\d+(?:\.\d+)?'
    pair=number+rb' '+number
    ops=[line.strip() for line in gap.strip().splitlines()]
    require(len(ops)>=7 and ops[0]==b'0 0 0 RG' and re.fullmatch(number+rb' w',ops[1]) and
            re.fullmatch(rb'q 1 0 0 1 '+pair+rb' cm',ops[2]) and
            all(re.fullmatch(pair+rb' [ml]',op) for op in ops[3:-2]) and
            ops[-2:]==[b'S',b'Q'],'diameter PDF graphics state')
    return text+sep+b'\n'+begin+second+end


def ink_extents(page,quad,origin,direction,*,split_diameter=False):
    """Return first and last ink along the run and distances below and above its baseline.

    The font's global descent also encloses the dimension underline. Only
    render the text in a private in-memory page, keeping the original strokes
    for vector clipping. Reject other stream layouts rather than guess.
    """
    import pymupdf
    layer=text_layer(page.read_contents(),split_diameter=split_diameter)
    with pymupdf.open() as copy:
        copy.insert_pdf(page.parent,from_page=page.number,to_page=page.number)
        sample=copy[0]
        sample.clean_contents()
        copy.update_stream(sample.get_contents()[0],layer)
        zoom=12
        clip=quad.rect+(-1,-1,1,1)
        require(0<clip.width<160 and 0<clip.height<160,'arc slot width text extent')
        mask=sample.get_pixmap(matrix=pymupdf.Matrix(zoom,zoom),clip=clip,
                               colorspace=pymupdf.csGRAY,alpha=True,annots=False)
        ux,uy=direction
        # Include antialiasing and the entire pixel, even for rotated text.
        left=right=top=bottom=None
        for i,a in enumerate(mask.samples[1::2]):
            if not a:
                continue
            y,x=divmod(i,mask.width)
            dx,dy=(x+mask.x+.5)/zoom-origin[0],(y+mask.y+.5)/zoom-origin[1]
            along,depth=dx*ux+dy*uy,dy*ux-dx*uy
            left=along if left is None else min(left,along)
            right=along if right is None else max(right,along)
            top=depth if top is None else min(top,depth)
            bottom=depth if bottom is None else max(bottom,depth)
        require(bottom is not None,'arc slot width ink')
        radius=(abs(ux)+abs(uy))/(2*zoom)
        return left-radius,right+radius,max(0,bottom+radius),max(0,radius-top)


def ink_depth(page,quad,origin,direction):
    return ink_bounds(page,quad,origin,direction)[2]


def check_arc_pdf(raw):
    # Poppler bbox sorts each oblique glyph separately on the 29.5.1 sheet.
    # Preserve native spans. Never join unrelated digits to a nearby suffix.
    import pymupdf
    with pymupdf.open(stream=raw,filetype='pdf') as doc:
        require(len(doc)==1,'arc slot page count')
        page=doc[0]
        words=[]
        labels=[]
        for block in page.get_text('dict',flags=pymupdf.TEXTFLAGS_TEXT)['blocks']:
            for line in block.get('lines',[]):
                for span in line['spans']:
                    text=span['text']
                    words.append((text,span['bbox']))
                    if re.fullmatch(r'8(?:[.,]0+)?贯穿',re.sub(r'\s','',text)):
                        quad=pymupdf.recover_quad(line['dir'],span)
                        labels.append((span['origin'],line['dir'],abs(quad.ur-quad.ul),
                                       span['ascender']*span['size'],
                                       ink_depth(page,quad,span['origin'],line['dir'])))
        check_words(words)
        require(len(labels)==1,'arc slot width on a single baseline')
        # This fixture exports its visible edges as stroked polylines. Test
        # against the actual vectors, not a raster or the whole slanted bbox.
        strokes=0
        for path in page.get_drawings():
            if path['type'] not in ('s','fs'):
                continue
            for op,*points in path['items']:
                require(op=='l','unverified arc slot PDF stroke')
                strokes+=1
                require(not crosses_label(*points,*labels[0],path['width']),
                        'arc slot width text crossed by PDF line')
        require(strokes>0,'arc slot PDF vectors missing')
