"""TC-SLOT-03 installed blind pocket evidence. Does not sign off visual review or printing."""
from collections import Counter
from itertools import combinations
import re

from check_drawing import require


R3_SITES=('r3front','r3rear')
R3_MODES=tuple('eng'+site+entry for site in R3_SITES for entry in ('part','drawing'))


def verify_delivery(data,mode):
    require(mode in R3_MODES and data.get('mode')==mode,'R3 command')
    drawing=mode.endswith('drawing')
    rear=mode.startswith('engr3rear')
    site='r3rear' if rear else 'r3front'
    views='5' if rear else '4'
    trial=data.get('trial')
    flag=site+'FilesVerified'
    require(isinstance(trial,dict) and data.get(flag) is True and
            data.get('inputPolicy')=='dedicated-win10' and data.get('moduleBeforeLoad') is False and
            data.get('closeMethod')=='WM_CLOSE' and data.get('detachedAt') and
            not any(k in data for k in ('inputChanged','beforeRegister','registerRequestedAt',
                                        'registeredAt','failedAt','deliveryBlocked','draftDiscard')),
            'R3 installed session')
    require(not any(re.match(r'^(?:(?:h|bm)\d|arcslot|notch|r3)',k,re.I)
                    for k in data if k!=flag),'foreign R3 receipt')
    for key in ('templateHash','probeHash'):
        require(isinstance(data.get(key),str) and re.fullmatch('[0-9A-F]{64}',data[key]),key)
    for record,key in ((data,'runId'),(trial,'fixtureId')):
        require(isinstance(record.get(key),str) and re.fullmatch('[a-f0-9]{32}',record[key]),key)
    require(data['runId']!=trial['fixtureId'],'run and fixture identity')
    require(trial.get('stage')=='passed' and trial.get('draftPair')=='saved' and
            trial.get('entryPoint')==('SLDDRW' if drawing else 'SLDPRT'),'R3 menu and output')
    fields=dict(Geometry='verified',Side='Rear' if rear else 'Front',DatumPrompt='verified',
                SavePrompt='verified',Reopened=views,Source='unchanged',ReviewButton='available',
                Formats='default',Delivery='SLDDRW+PDF')
    scale=trial.get(site+'WorkScale')
    require(isinstance(scale,str) and re.fullmatch('[1-9][0-9]*:[1-9][0-9]*',scale),'R3 sheet scale')
    for phase in ('Work','Saved'):
        web=trial.get(site+phase+'WebDisplay')
        require(web in ('text','native'),'R3 reference text')
        fields[phase+'WebDisplay']=web
        fields.update({phase+k:v for k,v in dict(Views=views,Scale=scale,X='0,17',Y='0,26',
                       Marks='36/22/4-R3',Depth='6/(10)',Section='A/1/988',References='verified').items()})
    hashes={'partHash',site+'PdfSha256',site+'DrawingSha256'}
    if drawing:
        fields.update(Input='unchanged',Initial='1/0/0',KeptWidth='90',Repeat='unchanged')
        hashes.add(site+'InputSha256')
        require(trial.get(site+'OpenLock') in ('present','absent'),'R3 drawing reopened')
    for key,value in fields.items():
        require(trial.get(site+key)==value,site+key)
    require(trial.get(site+'SheetMm') in ('210x297','420x297'),'R3 sheet')
    allowed={site+k for k in fields}|hashes|{site+'SheetMm','stage','draftPair','entryPoint',
                                          'commandIds','fixtureId'}
    if drawing:
        allowed.add(site+'OpenLock')
    require(set(trial)==allowed and isinstance(trial['commandIds'],str) and
            trial['commandIds']==data.get('commandIds'),'unexpected R3 evidence')
    require(all(isinstance(trial.get(k),str) and re.fullmatch('[a-f0-9]{64}',trial[k])
                and int(trial[k],16) for k in hashes) and len({trial[k] for k in hashes})==len(hashes),
            'R3 file digest')


# Stock, two X and two Y ordinates, opening, four radii, section depth and reference web.
EXPECTED=Counter(['90','70','16','0','17','0','26','36','22','4-R3','6','(10)'])


def nominal(text):
    token=re.sub(r'\s','',text).replace(',','.').replace('−','-').replace('–','-').replace('—','-')
    return re.sub(r'\.0+(?=\)?$)','',token)


def check_print(words,lines,ratio,width,height):
    """Reject frame indices (notably 6) as depth evidence. Coordinates are PDF points."""
    require(isinstance(ratio,str) and re.fullmatch('[1-9][0-9]*:[1-9][0-9]*',ratio),'R3 native ratio')
    n,d=map(int,ratio.split(':'))
    margin=10*72/25.4
    inside=[(nominal(text),box) for text,box in words
            if margin<box[0]<box[2]<width-margin and margin<box[1]<box[3]<height-margin]
    headers=[box for word,box in inside if word=='比例']
    require(len(headers)==1,'R3 unique scale header')
    left,_,right,bottom=headers[0]
    values=[word for word,(x,y,r,_) in inside if left<=(x+r)/2<=right and bottom<y<bottom+36 and word]
    require(values==[ratio],'R3 printed sheet ratio')
    # A3 reserves the rightmost 180 mm. A4 reserves the full inside width.
    require(any(abs(width*25.4/72-w)<.2 for w in (210,420)) and abs(height*25.4/72-297)<.2,
            'R3 seed format')
    title_left=width-190*72/25.4 if width*25.4/72>300 else margin
    drawing=[(word,box) for word,box in inside
             if box[2]<title_left or box[3]<height-66*72/25.4]
    labels=[(word,box) for word,box in drawing if re.fullmatch(r'(?:[0-9]+(?:\.[0-9]+)?|\([0-9]+(?:\.[0-9]+)?\)|4-R3)',word)]
    require(Counter(word for word,_ in labels)==EXPECTED,'R3 printed dimensions')
    require(not any('贯' in word or '穿' in word or ('R' in word and word!='4-R3')
                    or word in ('10','(6)') for word,_ in drawing),'R3 unexpected feature text')
    captions=[c for word,_ in drawing for c in re.findall(r'([A-Z])-\1',word)]
    require(captions==['A'],'R3 section caption')
    for (_,a),(_,b) in combinations(labels,2):
        require(min(a[2],b[2])<=max(a[0],b[0]) or min(a[3],b[3])<=max(a[1],b[1]),
                'R3 overlapping printed dimensions')
    # Check that the paper span and title both follow the reopened native scale.
    left,_,right,bottom=next(box for word,box in labels if word=='90')
    spans=[abs(x-X) for (x,y),(X,Y) in lines if abs(y-Y)<.05 and
           min(x,X)<left<right<max(x,X) and abs(bottom-y)<3 and abs((x+X-left-right)/2)<2]
    require(len(spans)==1 and abs(spans[0]*25.4/72-90*n/d)<.1,'R3 printed stock span')


def check_r3_pdf(raw,ratio):
    import pymupdf
    with pymupdf.open(stream=raw,filetype='pdf') as doc:
        require(len(doc)==1 and doc[0].rotation==0,'R3 one original sheet')
        page=doc[0]
        words=[(s['text'],s['bbox']) for block in page.get_text('dict',flags=pymupdf.TEXTFLAGS_TEXT)['blocks']
               for line in block.get('lines',[]) for s in line['spans']]
        lines=[pts for path in page.get_drawings() if path['type'] in ('s','fs')
               for op,*pts in path['items'] if op=='l']
        check_print(words,lines,ratio,page.rect.width,page.rect.height)
