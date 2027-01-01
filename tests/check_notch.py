"""TC-SLOT-03 installed menu receipts and exported marks. No print acceptance."""
from collections import Counter
from math import floor
import re

from check_arcslot import crosses_label, ink_bounds
from check_drawing import require


def verify_delivery(data,mode):
    require(mode in ('engnotchpart','engnotchdrawing') and data.get('mode')==mode,'notch command')
    trial=data.get('trial')
    require(isinstance(trial,dict) and data.get('notchFilesVerified') is True and
            data.get('inputPolicy')=='dedicated-win10' and data.get('moduleBeforeLoad') is False and
            data.get('closeMethod')=='WM_CLOSE' and data.get('detachedAt') and
            not any(k in data for k in ('inputChanged','beforeRegister','registerRequestedAt',
                                        'registeredAt','failedAt','deliveryBlocked','draftDiscard')),
            'notch installed session')
    require(not any(re.match(r'^(?:(?:h|bm)\d|arcslot|notch)',k,re.I)
                    for k in data if k!='notchFilesVerified'),'foreign notch receipt')
    for key in ('templateHash','probeHash'):
        require(isinstance(data.get(key),str) and re.fullmatch('[0-9A-F]{64}',data[key]),key)
    for record,key in ((data,'runId'),(trial,'fixtureId')):
        require(isinstance(record.get(key),str) and re.fullmatch('[a-f0-9]{32}',record[key]),key)
    require(data['runId']!=trial['fixtureId'],'run and fixture identity')
    drawing=mode.endswith('drawing')
    require(trial.get('stage')=='passed' and trial.get('draftPair')=='saved' and
            trial.get('entryPoint')==('SLDDRW' if drawing else 'SLDPRT'),'notch menu and output')
    fields=dict(Geometry='verified',DatumPrompt='verified',SavePrompt='verified',Reopened='3',Source='unchanged',
                ReviewButton='available',Formats='default',Delivery='SLDDRW+PDF')
    scale=trial.get('notchWorkScale')
    require(isinstance(scale,str) and re.fullmatch('[1-9][0-9]*:[1-9][0-9]*',scale),'notch sheet scale')
    for phase in ('Work','Saved'):
        fields[phase+'Scale']=scale
        fields.update({phase+k:v for k,v in dict(Views='3',X='0,48,67',Y='0,125,130',
                         Marks=','.join(['10/33/Through']*4),References='verified').items()})
    hashes={'partHash','notchPdfSha256','notchDrawingSha256'}
    if drawing:
        fields.update(Input='unchanged',Initial='4/0/0',KeptX='0,48,67',Repeat='unchanged')
        hashes.add('notchInputSha256')
        require(trial.get('notchOpenLock') in ('present','absent'),'notch drawing reopened')
    for key,value in fields.items():
        require(trial.get('notch'+key)==value,'notch'+key)
    require(trial.get('notchSheetMm') in ('210x297','420x297'),'notch sheet')
    allowed={'notch'+k for k in fields}|hashes|{'notchSheetMm','stage','draftPair','entryPoint',
                                               'commandIds','fixtureId'}
    if drawing:
        allowed.add('notchOpenLock')
    require(set(trial)==allowed and isinstance(trial['commandIds'],str) and
            trial['commandIds']==data.get('commandIds'),'unexpected notch evidence')
    require(all(isinstance(trial.get(k),str) and re.fullmatch('[a-f0-9]{64}',trial[k]) for k in hashes)
            and len({trial[k] for k in hashes})==len(hashes),'notch file digest')


# The two vertical mouths carry X locations, the two horizontal mouths Y.
# Each opening needs a separate width and far-tangent length even when equal.
HORIZONTAL=Counter(['150','16','0','125','130','10贯穿','10贯穿','33','33'])
VERTICAL=Counter(['160','0','48','67','10贯穿','10贯穿','33','33'])


def nominal(text):
    token=re.sub(r'\s','',text).replace(',','.')
    return re.sub(r'\.0+(?=贯穿$|$)','',token)


def check_words(words):
    tokens=[nominal(text) for text,_ in words]
    counts=Counter(tokens)
    expected=HORIZONTAL+VERTICAL
    for value,count in expected.items():
        require(counts[value]==count,'printed notch dimension '+value)
    positions={tuple(box) for token,(_,box) in zip(tokens,words) if token in expected}
    require(len(positions)==sum(expected.values()),'coincident notch labels')
    text=' '.join(tokens)
    require(text.count('穿')==4 and not re.search(r'([A-Z])\s*[-–—−]\s*\1',text) and
            not any(re.fullmatch(r'(?:[0-9]+[xX×-]?)?R[0-9.]+',s) for s in tokens),
            'unexpected notch through note, radius or section')


def width_hit(a,b,origin,direction,width,above,below,padding,pen,page_height=None):
    if not crosses_label(a,b,origin,direction,width,above,below,pen):
        return False
    if padding is None:
        return True
    # R176: SW ends a parallel dimension line at the outer edge of the
    # literal blanks. PDF coordinates differed by up to 0.021 mm. A leader,
    # witness, or contour entering the box still fails even over blank space.
    ux,uy=direction
    if abs((b[1]-a[1])*ux-(b[0]-a[0])*uy)>1e-6:
        return True
    lo,hi=sorted((x-origin[0])*ux+(y-origin[1])*uy for x,y in (a,b))
    tolerance=.025*72/25.4
    left,right=padding
    # R177. In the unrotated 29.5.1 output the upward run ends at
    # PDF Y=586.995..., while its vector stops on the 586.9 pt grid.
    # Compare that exact grid point in bottom-left coordinates. Do not
    # enlarge the tolerance or round the measured clearance to the ink.
    grid_end=False
    if page_height is not None and (ux,uy)==(0,-1):
        y=page_height-origin[1]
        grid_end=abs(y+lo-floor((y+width)*10)/10)<.0002
    if lo < -tolerance and abs(hi)<=tolerance:
        gap=left-hi
    elif hi > width+tolerance and (abs(lo-width)<=tolerance or grid_end):
        gap=lo-right
    else:
        return True
    return gap-pen/2 < 1.30*72/25.4


def check_notch_pdf(raw):
    """Inspect the original PDF text runs and width labels, without a raster substitute."""
    import pymupdf
    with pymupdf.open(stream=raw,filetype='pdf') as doc:
        require(len(doc)==1,'notch page count')
        page=doc[0]
        require(page.rotation==0 and page.cropbox==page.mediabox,'notch PDF coordinate system')
        words=[]
        widths=[]
        horizontal,vertical=Counter(),Counter()
        expected=HORIZONTAL+VERTICAL
        # Never count spaces inferred from glyph positioning as padding.
        flags=pymupdf.TEXTFLAGS_TEXT | pymupdf.TEXT_INHIBIT_SPACES
        for block in page.get_text('dict',flags=flags)['blocks']:
            for line in block.get('lines',[]):
                ux,uy=line['dir']
                for span in line['spans']:
                    words.append((span['text'],span['bbox']))
                    value=nominal(span['text'])
                    if value not in expected:
                        continue
                    require(abs(ux)<1e-5 or abs(uy)<1e-5,'oblique notch dimension')
                    counter=vertical if abs(ux)<1e-5 else horizontal
                    counter[value]+=1
                    if value=='10贯穿':
                        widths.append((line['dir'],span))
        check_words(words)
        require(horizontal==HORIZONTAL and vertical==VERTICAL,'notch dimension orientations')
        labels=[]
        for direction,span in widths:
            quad=pymupdf.recover_quad(direction,span)
            left,right,below=ink_bounds(page,quad,span['origin'],direction)
            padding=(left,right) if span['text']=='   10 贯穿   ' else None
            labels.append((span['origin'],direction,abs(quad.ur-quad.ul),
                           span['ascender']*span['size'],below,padding))
        strokes=0
        for path in page.get_drawings():
            if path['type'] not in ('s','fs'):
                continue
            for op,*points in path['items']:
                require(op=='l','unverified notch PDF stroke')
                strokes+=1
                require(not any(width_hit(*points,*label,path['width'],page.rect.height) for label in labels),
                        'notch width text crossed by PDF line')
        require(strokes>0,'notch PDF vectors missing')


def verify_scale_marks(words,segments,ratio):
    """TC-SLOT-03 standard GB seed. Independently measure the 150 mm top dimension."""
    require(isinstance(ratio,str) and re.fullmatch('[1-9][0-9]*:[1-9][0-9]*',ratio),'native ratio')
    numerator,denominator=map(int,ratio.split(':'))
    headers=[box for word,box in words if nominal(word)=='比例']
    widths=[box for word,box in words if nominal(word)=='150']
    require(len(headers)==len(widths)==1,'unique scale header and plate width')
    left,_,right,bottom=headers[0]
    values=[nominal(word) for word,(x,y,r,_) in words if
            left<=(x+r)/2<=right and bottom<y<bottom+36 and nominal(word)]
    require(values==[ratio],'printed sheet ratio')
    left,_,right,bottom=widths[0]
    spans=[abs(x-X) for (x,y),(X,Y) in segments if abs(y-Y)<.05 and
           min(x,X)<left<right<max(x,X) and abs(bottom-y)<3 and
           abs((x+X-left-right)/2)<2]
    require(len(spans)==1 and abs(spans[0]*25.4/72-150*numerator/denominator)<.1,
            'printed notch plate width inconsistent with sheet ratio')


def check_notch_scale(raw,ratio):
    import pymupdf
    with pymupdf.open(stream=raw,filetype='pdf') as doc:
        require(len(doc)==1,'notch scale page')
        page=doc[0]
        words=[(s['text'],s['bbox']) for block in page.get_text('dict',flags=pymupdf.TEXTFLAGS_TEXT)['blocks']
               for line in block.get('lines',[]) for s in line['spans']]
        lines=[pts for path in page.get_drawings() if path['type'] in ('s','fs')
               for op,*pts in path['items'] if op=='l']
        verify_scale_marks(words,lines,ratio)
