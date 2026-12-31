"""BM-02 / TC-ERR-01. Audit the installed part command and its original export."""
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
FILES={'demo.SLDPRT':'partHash',STEM+'.SLDDRW':'bm02DrawingSha256',STEM+'.pdf':'bm02PdfSha256'}
SITES=((35,30,5),(90,30,6.8))


def verify_delivery(data,mode=MODE):
    trial=data['trial']
    require(mode==MODE==data.get('mode') and data.get('bm02FilesVerified') is True and
            data.get('closeMethod')=='WM_CLOSE' and data.get('moduleBeforeLoad') is False and
            data.get('detachedAt') and data.get('inputPolicy')=='dedicated-win10' and
            not any(k in data for k in ('inputChanged','beforeRegister','registerRequestedAt',
                                        'registeredAt','failedAt')),'installed BM-02 session')
    require(not any(re.match(r'(?:h|bm)[0-9]{2}',k,re.I) and not k.startswith('bm02')
                    for row in (data,trial) for k in row),'foreign bore evidence')
    require(not any(re.match(r'bm02(Input|Initial|KeptX|Repeat|OpenLock|Dwg|Dxf|Preview|Auxiliary|'
                             r'Discard|Pilot|Blockers|Mismatch|Check|Cut|Section)|draftDiscard|deliveryBlocked',k,re.I)
                    for k in trial),'unexpected drawing, diagnostic or blocked evidence')
    for key in ('templateHash','probeHash'):
        require(isinstance(data.get(key),str) and re.fullmatch('[0-9A-F]{64}',data[key]),key)
    for row,key in ((data,'runId'),(trial,'fixtureId')):
        require(isinstance(row.get(key),str) and re.fullmatch('[0-9a-f]{32}',row[key]),key)
    require(data['runId']!=trial['fixtureId'],'run and fixture identity')
    for key,value in dict(entryPoint='SLDPRT',draftPair='saved',bm02Bound='plain-through-2',
                          bm02Source='unchanged',bm02Reopened='3',bm02ReviewButton='available',
                          bm02DatumPrompt='verified',bm02SavePrompt='verified',bm02Formats='default',
                          bm02Delivery='SLDDRW+PDF',bm02Rim='35,30,5/90,30,6.8').items():
        require(trial.get(key)==value,key)
    require(trial.get('bm02SheetMm') in SHEETS,'BM-02 sheet')
    for prefix in ('bm02Work','bm02Saved'):
        for key,value in dict(X='0,35,90',Y='0,30,150',Widths='250',Thickness='15',
                              XOverrides='0',YOverrides='0',Views='3',Sections='0',Face='both',
                              Marks='D5:THRU,D6.8:THRU',References='verified',Remaining='0/0',
                              Segments='1/1',Threads='0').items():
            require(trial.get(prefix+key)==value,prefix+key)
        for index,diameter in enumerate((r'5(?:\.0+)?',r'6\.80*')):
            key=prefix+'Printed'+str(index)
            raw=trial.get(key)
            require(isinstance(raw,str) and re.fullmatch('<MOD-DIAM>'+diameter+'(?:完全)?贯穿',raw)
                    and raw==trial.get('bm02WorkPrinted'+str(index)),key)
        for axis in ('XRefs','YRefs'):
            refs=trial.get(prefix+axis)
            require(isinstance(refs,str) and len(refs.split('/'))==3 and
                    all(re.fullmatch(r'[ES](?:\+[ES])*',ref) and 'E' in ref for ref in refs.split('/')),
                    prefix+axis)
    keys=set(FILES.values())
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


def check_callouts(lines,words):
    text=''.join(w for w,_ in words)
    require(text.count('穿')==2 and not re.search(
        r'[MＭ]\s*\d|螺纹|底孔|攻丝|配合|销孔|盲孔|剖[面视]|([A-Z])\s*[-–—−]\s*\1',text,re.I),
        'BM-02 incorrect semantics, callout count or section')
    (left,bottom),scale=_front(lines)
    leaders=[]
    for x,y,d in SITES:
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
        _plain_row(lines,words,hits[0][1],d)
        leaders.append(hits[0])
    (a,b),(c,d)=leaders
    require(not (side(a,b,c)*side(a,b,d)<0 and side(c,d,a)*side(c,d,b)<0),'BM-02 crossed leaders')


def check_pdf(raw):
    svg=subprocess.run(['pdftocairo','-svg','-','-'],input=raw,stdout=subprocess.PIPE,
                       check=True,timeout=30).stdout
    check_callouts(list(segments(BytesIO(svg))),pdf_words(raw))


def check_files(root,trial):
    output=root/'demo-复核'
    require(not root.is_symlink() and root.is_dir() and not output.is_symlink() and output.is_dir()
            and {p.name for p in root.iterdir()}=={'demo.SLDPRT','demo-复核'}
            and {p.name for p in output.iterdir()}=={'demo-复核.SLDDRW','demo-复核.pdf'},
            'BM-02 archive layout')
    for name,key in FILES.items():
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
        rows.append(dict(type='through-hole',geometry=dict(x=x,y=y,diameter=d,depth=thickness,
                         through=True,remaining=float(remaining)),semantic='plain',view='front',thread=None))
    return dict(case='TC-ERR-01',part='BM-02',units='mm',stock=[width,height,thickness],
                runId=data['runId'],fixtureId=t['fixtureId'],revision=data['revision'],
                engineerHash=data['engineerHash'],probeHash=data['probeHash'],templateHash=data['templateHash'],
                files={name:t[key] for name,key in FILES.items()},features=rows)


def audit(stage,out,fetch=False):
    from check_engineer import verify_product
    require(out.name==MODE and host_alias()=='win10','installed Win10 BM-02 mode')
    raw=(out/'result.json').read_bytes()
    data=json.loads(raw)
    verify_product(data,MODE,sha256((stage/'SWPlateAssistant.dll').read_bytes()).hexdigest().upper())
    require(data['templateHash']==sha256((stage/'templates.json').read_bytes()).hexdigest().upper(),
            'factory template mismatch')
    folder=Path('reports/runs')/(MODE+'-'+data['runId'])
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
            for name in FILES:
                subprocess.run(['scp','-q','-oBatchMode=yes','-oConnectTimeout=8',
                                f'win10:AppData/Local/SWOffline/fixtures/{fixture}/{name}',root/name],
                               check=True,timeout=90)
            check_files(root,trial)
            root.rename(dest)
    else:
        check_files(dest,trial)
    pdf=(dest/(STEM+'.pdf')).read_bytes()
    require(sha256(pdf).hexdigest()==trial['bm02PdfSha256'],'BM-02 PDF changed')
    check_page(subprocess.check_output(['pdfinfo','-'],input=pdf,env=dict(os.environ,LC_ALL='C'),
                                       timeout=15).decode(errors='replace'),trial['bm02SheetMm'])
    check_pdf(pdf)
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
    args=parser.parse_args()
    print('BM-02 TC-ERR-01 original files and printed callouts checked:',audit(args.stage,args.out,args.fetch))
    print('Host inventory:',args.out/'features.json')
    print('Visual review and physical print acceptance pending.')
