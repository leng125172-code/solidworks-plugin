"""Check original single-hole files (H07, H08, H12) from the installed menu. No visual or print acceptance."""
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
from check_slots import segments
from check_finish import CHANNEL_SITES, FINISH_MODES, FINISH_SITES, check_finish_pdf
from check_r3 import R3_MODES, R3_SITES, check_r3_pdf
from check_single_pdf import check_single_pdf
from h13_callouts import check_rows
from h13_threads import pdf_words
from offline_host import host_alias

ROOT=Path(__file__).resolve().parents[1]
MODE='engh07part'
DRAWING='engh07drawing'
STEM='demo-复核/demo-复核'
# X, Y, selected outer rim, printed symbol roles, remaining stock, axial segments.
SPECS={
    'h07':('0,75','0,45,90','75,45,15','D6:THRU,D10:Z10,D15:Z4','0','3'),
    'h08':('0,105','0,45,90','105,45,10','D10/D8:THRU,TAPER1:10','0','1'),
    'h12':('0,105','0,15,90','105,15,14','D8:Z14,D14:Z4,SHOULDER90,TIP118','3.596558','4'),
}
BY_MODE={}
for site in (*SPECS,'arcslot','notch',*R3_SITES,*FINISH_SITES):
    pair={'demo.SLDPRT':'partHash',STEM+'.SLDDRW':site+'DrawingSha256',STEM+'.pdf':site+'PdfSha256'}
    BY_MODE['eng'+site+'part']=pair
    BY_MODE['eng'+site+'drawing']={**pair,'demo.SLDDRW':site+'InputSha256'}
BY_MODE[DRAWING].update({STEM+'.dwg':'h07DwgSha256',STEM+'.dxf':'h07DxfSha256'})
FILES=BY_MODE[MODE]
SHEETS={'210x297':(210,297),'420x297':(420,297)}


def verify_delivery(data,mode=MODE):
    trial=data['trial']
    require(mode in BY_MODE and mode[3:6] in SPECS and data.get('mode')==mode,'single bore mode')
    site=mode[3:6]
    x,y,rim,marks,remaining,segments_count=SPECS[site]
    require(not any(re.match(r'h[0-9]{2}',k,re.I) and not k.startswith(site)
                    for record in (data,trial) for k in record),'foreign hole evidence')
    require(data.get(site+'FilesVerified') is True and
            data.get('closeMethod')=='WM_CLOSE' and data.get('moduleBeforeLoad') is False and
            data.get('detachedAt') and
            data.get('inputPolicy')=='dedicated-win10' and not any(k in data for k in
                ('inputChanged','beforeRegister','registerRequestedAt','registeredAt','failedAt')),
            'installed single bore session')
    for key in ('templateHash','probeHash'):
        require(isinstance(data.get(key),str) and re.fullmatch('[0-9A-F]{64}',data[key]),key)
    for record,key in ((data,'runId'),(trial,'fixtureId')):
        require(isinstance(record.get(key),str) and re.fullmatch('[0-9a-f]{32}',record[key]),key)
    require(data['runId']!=trial['fixtureId'],'run and fixture identity')
    expected=dict(Bound=site.upper(),Reopened='3',Source='unchanged',ReviewButton='available',
                  Formats='default',Delivery='SLDDRW+PDF',Rim=rim)
    drawing=mode.endswith('drawing')
    require(trial.get('entryPoint')==('SLDDRW' if drawing else 'SLDPRT') and
            trial.get('draftPair')=='saved','entry and delivery')
    if drawing:
        expected.update(Input='unchanged',Initial='3/0/0',KeptX=x,Repeat='unchanged')
    else:
        require(not any(k.startswith(site+suffix) for k in trial
                        for suffix in ('Input','Initial','KeptX','Repeat','OpenLock')),
                'drawing receipt on part command')
    if mode==DRAWING:
        expected.update(Delivery='SLDDRW+PDF+DWG+DXF',Formats='default/none/DWG/all')
    else:
        require(not any(k.startswith((site+'Dwg',site+'Dxf')) for k in trial),'unexpected CAD files')
    for key,value in expected.items():
        require(trial.get(site+key)==value,site+key)
    require(trial.get(site+'SheetMm') in SHEETS,site+' sheet')
    for prefix in (site+'Work',site+'Saved'):
        # Older H07 receipts predate explicit stock and segment counts.
        for suffix,value in (('Remaining',remaining),('Segments',segments_count)):
            if site!='h07' or prefix+suffix in trial:
                require(trial.get(prefix+suffix)==value,prefix+suffix)
        # Read each diameter paired with its depth, not a sorted list of lengths.
        for suffix,value in dict(X=x,Y=y,Widths='120',XOverrides='0',YOverrides='0',
                                 Views='3',Sections='0',Face='front',
                                 Marks=marks,References='verified').items():
            require(trial.get(prefix+suffix)==value,prefix+suffix)
        for axis,count in (('X',2),('Y',3)):
            refs=trial.get(prefix+axis+'Refs')
            require(isinstance(refs,str) and len(refs.split('/'))==count and
                    all(re.fullmatch(r'[ES](?:\+[ES])*',ref) and 'E' in ref for ref in refs.split('/')),
                    prefix+axis+'Refs')
    forbidden=tuple(site+s for s in ('Preview','Auxiliary','Discard','Pilot','Blockers',
                                     'Check','Cut','Section'))+('draftDiscard','deliveryBlocked')
    require(not any(k.startswith(forbidden) for k in trial),'diagnostic or blocked')
    keys=set(BY_MODE[mode].values())
    require({k for k in trial if k.lower().endswith(('sha256','hash'))}==keys,'unexpected file receipt')
    hashes=[trial[key] for key in keys]
    require(all(isinstance(h,str) and re.fullmatch('[0-9a-f]{64}',h) for h in hashes)
            and len(set(hashes))==len(hashes),'distinct single bore source and delivery hashes')


def check_page(info,sheet):
    size=re.search(r'^Page size:\s+([0-9.]+) x ([0-9.]+) pts',info,re.M)
    require(sheet in SHEETS and re.search(r'^Pages:\s+1\s*$',info,re.M)
            and re.search(r'^Page rot:\s+0\s*$',info,re.M) and size
            and all(abs(float(n)*25.4/72-mm)<.2 for n,mm in zip(size.groups(),SHEETS[sheet])),
            'one single bore sheet matching the reopened drawing')


def check_printed_hole(lines,words):
    # A4 and A3 share the four-millimetre printed text style. Find the shelf
    # from the top row, without fixing it to any particular paper position.
    text=''.join(word for word,_ in words)
    require(not re.search(r'([A-Z])\s*[-–—−]\s*\1',text),'H07 unexpected section caption')
    require(text.count('穿')==1,'H07 expected one through-hole annotation')
    (x0,y0,x1,y1),=(box for word,box in words if '穿' in word)
    x,y=(x0+x1)/2,(y0+y1)/2
    shelves=[(a,b) for a,b in lines if abs(a[1]-b[1])<.05 and abs(a[0]-b[0])>10
             and min(a[0],b[0])<=x<=max(a[0],b[0]) and abs(a[1]-y-2.5)<1]
    require(len(shelves)==1,'H07 missing or repeated shelf')
    elbows=[p for p in shelves[0] for a,b in lines if min(dist(p,a),dist(p,b))<.1
            and abs(a[0]-b[0])>1 and abs(a[1]-b[1])>1 and dist(a,b)>5]
    require(len(elbows)==1,'H07 missing or ambiguous leader')
    check_rows('H07',elbows[0],lines,words)


def check_pdf(raw):
    svg=subprocess.run(['pdftocairo','-svg','-','-'],input=raw,stdout=subprocess.PIPE,
                       check=True,timeout=30).stdout
    check_printed_hole(list(segments(BytesIO(svg))),pdf_words(raw))


def check_files(root,trial,mode=MODE):
    require(not root.is_symlink() and not (root/'demo-复核').is_symlink(),'single bore fixture directory')
    if mode.endswith('part'):
        require(not os.path.lexists(root/'demo.SLDDRW'),'unexpected '+mode[3:6].upper()+' input drawing')
    output=root/'demo-复核'
    require(output.is_dir() and {path.name for path in output.iterdir()}==
            {Path(name).name for name in BY_MODE[mode] if '/' in name},'unexpected delivery files')
    for name,key in BY_MODE[mode].items():
        path=root/name
        require(not path.is_symlink() and path.is_file() and path.stat().st_size>0 and
                sha256(path.read_bytes()).hexdigest()==trial[key],key)


def audit(stage,out,fetch=False):
    from check_engineer import verify_product
    mode=out.name
    require(mode in BY_MODE and host_alias()=='win10','installed Win10 single bore mode')
    site=mode[3:].removesuffix('drawing').removesuffix('part')
    raw=(out/'result.json').read_bytes()
    data=json.loads(raw)
    verify_product(data,mode,sha256((stage/'SWPlateAssistant.dll').read_bytes()).hexdigest().upper())
    require(data['templateHash']==sha256((stage/'templates.json').read_bytes()).hexdigest().upper(),
            'factory template mismatch')
    folder=Path('reports/runs')/(mode+'-'+data['runId'])
    markers=[s for s in (out/'controller.log').read_text().splitlines() if s.startswith('Trial evidence:')]
    require(markers==['Trial evidence: '+str(folder)] and (ROOT/folder/'output.log').read_bytes()==raw,
            'single bore run evidence')
    trial=data['trial']
    fixture=trial['fixtureId']
    dest=out/fixture
    if fetch:
        require(not os.path.lexists(dest),'existing single bore evidence')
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
    # Retain the exact files for investigation even if the printed output fails.
    check_page(subprocess.check_output(['pdfinfo',dest/(STEM+'.pdf')],env=dict(os.environ,LC_ALL='C'),
                                       text=True,errors='replace',timeout=15),trial[site+'SheetMm'])
    pdf=(dest/(STEM+'.pdf')).read_bytes()
    require(sha256(pdf).hexdigest()==trial[site+'PdfSha256'],site+' PDF changed')
    if site in CHANNEL_SITES:
        from check_channel_pdf import check_channel_pdf
        check_channel_pdf(pdf,trial[site+'SavedScale'],mode,trial[site+'SheetMm'])
    elif mode in FINISH_MODES:
        check_finish_pdf(pdf,trial[site+'SavedScale'],mode,trial[site+'SheetMm'])
    elif mode in R3_MODES:
        check_r3_pdf(pdf,trial[site+'SavedScale'])
    elif site=='notch':
        from check_notch import check_notch_pdf, check_notch_scale
        check_notch_pdf(pdf)
        check_notch_scale(pdf,trial['notchSavedScale'])
    elif site=='arcslot':
        from check_arcslot import check_arc_pdf
        check_arc_pdf(pdf)
    elif site=='h07':
        check_pdf(pdf)
    else:
        check_single_pdf(pdf,int(site[1:]))
    return dest


if __name__=='__main__':
    import argparse
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stage',type=Path)
    parser.add_argument('out',type=Path)
    parser.add_argument('--fetch',action='store_true')
    args=parser.parse_args()
    dest=audit(args.stage,args.out,args.fetch)
    print('Installed',args.out.name,'files, sheet and printed callout checked:',dest)
    print('Visual review and physical print acceptance pending.')
