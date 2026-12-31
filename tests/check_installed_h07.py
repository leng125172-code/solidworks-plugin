"""Check original H07 files from the installed menu. No visual or print acceptance."""
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory

from check_drawing import require
from offline_host import host_alias

ROOT=Path(__file__).resolve().parents[1]
MODE='engh07part'
STEM='demo-复核/demo-复核'
FILES={'demo.SLDPRT':'partHash',STEM+'.SLDDRW':'h07DrawingSha256',STEM+'.pdf':'h07PdfSha256'}
SHEETS={'210x297':(210,297),'420x297':(420,297)}


def verify_delivery(data):
    trial=data['trial']
    require(data.get('mode')==MODE and data.get('h07FilesVerified') is True and
            data.get('closeMethod')=='WM_CLOSE' and data.get('moduleBeforeLoad') is False and
            data.get('detachedAt') and not any(k.startswith('h13') for k in data) and
            data.get('inputPolicy')=='dedicated-win10' and not any(k in data for k in
                ('inputChanged','beforeRegister','registerRequestedAt','registeredAt','failedAt')),
            'installed H07 session')
    for key in ('templateHash','probeHash'):
        require(isinstance(data.get(key),str) and re.fullmatch('[0-9A-F]{64}',data[key]),key)
    for record,key in ((data,'runId'),(trial,'fixtureId')):
        require(isinstance(record.get(key),str) and re.fullmatch('[0-9a-f]{32}',record[key]),key)
    for key,value in dict(entryPoint='SLDPRT',h07Bound='H07',h07Reopened='4',h07Source='unchanged',
                          draftPair='saved',h07CutMm='4,6,10,10,15',h07Rim='75,45,15').items():
        require(trial.get(key)==value,key)
    require(trial.get('h07SheetMm') in SHEETS,'H07 sheet')
    for prefix in ('h07Work','h07Saved'):
        for suffix,value in dict(X='0,75',Y='0,45,90',Widths='120',XOverrides='0',YOverrides='0',
                                 Marks='D10,D15,D6,Z10,Z4',References='verified').items():
            require(trial.get(prefix+suffix)==value,prefix+suffix)
        for axis,count in (('X',2),('Y',3)):
            refs=trial.get(prefix+axis+'Refs')
            require(isinstance(refs,str) and len(refs.split('/'))==count and
                    all(re.fullmatch(r'[0-9]+(?:\+[0-9]+)*',ref) for ref in refs.split('/')),
                    prefix+axis+'Refs')
    forbidden=('h13','h07Preview','h07Auxiliary','h07Discard','h07Pilot','h07Blockers','draftDiscard','deliveryBlocked')
    require(not any(k.startswith(forbidden) for k in trial),'diagnostic or blocked')
    hashes=[trial.get(key) for key in FILES.values()]
    require(all(isinstance(h,str) and re.fullmatch('[0-9a-f]{64}',h) for h in hashes)
            and len(set(hashes))==len(hashes),'distinct H07 source and delivery hashes')


def check_page(info,sheet):
    size=re.search(r'^Page size:\s+([0-9.]+) x ([0-9.]+) pts',info,re.M)
    require(sheet in SHEETS and re.search(r'^Pages:\s+1\s*$',info,re.M)
            and re.search(r'^Page rot:\s+0\s*$',info,re.M) and size
            and all(abs(float(n)*25.4/72-mm)<.2 for n,mm in zip(size.groups(),SHEETS[sheet])),
            'one H07 sheet matching the reopened drawing')


def check_files(root,trial):
    require(not root.is_symlink() and not (root/'demo-复核').is_symlink(),'H07 fixture directory')
    for name,key in FILES.items():
        path=root/name
        require(not path.is_symlink() and path.is_file() and path.stat().st_size>0 and
                sha256(path.read_bytes()).hexdigest()==trial[key],key)


def audit(stage,out,fetch=False):
    from check_engineer import verify_product
    require(out.name==MODE and host_alias()=='win10','installed Win10 H07 mode')
    raw=(out/'result.json').read_bytes()
    data=json.loads(raw)
    verify_product(data,MODE,sha256((stage/'SWPlateAssistant.dll').read_bytes()).hexdigest().upper())
    require(data['templateHash']==sha256((stage/'templates.json').read_bytes()).hexdigest().upper(),
            'factory template mismatch')
    folder=Path('reports/runs')/(MODE+'-'+data['runId'])
    markers=[s for s in (out/'controller.log').read_text().splitlines() if s.startswith('Trial evidence:')]
    require(markers==['Trial evidence: '+str(folder)] and (ROOT/folder/'output.log').read_bytes()==raw,
            'H07 run evidence')
    trial=data['trial']
    fixture=trial['fixtureId']
    dest=out/fixture
    if fetch:
        require(not os.path.lexists(dest),'existing H07 evidence')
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
    # Retain the exact files for investigation even if the PDF size fails.
    check_page(subprocess.check_output(['pdfinfo',dest/(STEM+'.pdf')],env=dict(os.environ,LC_ALL='C'),
                                       text=True,errors='replace',timeout=15),trial['h07SheetMm'])
    return dest


if __name__=='__main__':
    import argparse
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stage',type=Path)
    parser.add_argument('out',type=Path)
    parser.add_argument('--fetch',action='store_true')
    args=parser.parse_args()
    dest=audit(args.stage,args.out,args.fetch)
    print('Installed H07 files and sheet checked:',dest)
    print('Visual review and physical print acceptance pending.')
