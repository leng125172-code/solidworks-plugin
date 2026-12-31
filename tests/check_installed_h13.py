"""Collect the installed menu's unmodified H13 delivery. Never render or export."""
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory

from check_drawing import require
from check_h13_leaders import verify_pdf
from h13_proof import AXES, right_column


ENTRIES={'engh13part':'SLDPRT', 'engh13drawing':'SLDDRW'}


def verify_delivery(data,mode):
    require(mode in ENTRIES and data.get('mode')==mode,'H13 mode')
    trial=data['trial']
    require(data.get('h13FilesVerified') is True and data.get('closeMethod')=='WM_CLOSE'
            and data.get('detachedAt') and not any(k in data for k in
                ('beforeRegister','registerRequestedAt','registeredAt')), 'installed session')
    require(re.fullmatch('[0-9A-F]{64}',data.get('templateHash','')), 'installed template')
    require(re.fullmatch('[0-9a-f]{32}',trial.get('fixtureId','')), 'fixture')
    selection=data.get('h13Template')
    require(isinstance(selection,dict) and selection.get('source') in ('factory','configured')
            and all(isinstance(selection.get(k),str) and re.fullmatch('[A-F0-9]{64}',selection[k])
                    for k in ('config','drawing','format'))
            and all(selection[k]==trial.get('h13Template_'+k) for k in ('source','config','drawing','format'))
            and (selection['source']=='factory')==(selection['config']==data['templateHash']),
            'actual template and reopened sheet')
    expected=dict(entryPoint=ENTRIES[mode],h13Views='3',h13Bound='12',h13SheetMm='420x297',
                  h13HiddenViews='visible/visible/visible',h13Dimensions='23/1/0',
                  h13ThreadFirst='H10/H11',h13ReopenedThreadFirst='H10/H11',
                  h13X='0,15,45,75,105,120',h13Y='0,15,45,75,90',h13ReviewButton='available',
                  draftPair='saved',h13Delivery='SLDDRW+PDF',h13Reopened='3',h13Source='unchanged')
    drawing_fields=dict(h13Input='unchanged',h13Initial='6/0/0',h13KeptX=expected['h13X'],
                        h13Repeat='unchanged')
    hash_keys=['partHash','h13DrawingSha256','h13PdfSha256']
    if mode=='engh13drawing':
        expected.update(drawing_fields)
        hash_keys.append('h13InputSha256')
    else:
        require('h13InputSha256' not in trial and drawing_fields.keys().isdisjoint(trial),'unexpected input drawing')
    for key,value in expected.items():
        require(trial.get(key)==value,key)
    require(not any(k.startswith(('h13Preview','h13Auxiliary','h13Discard','h13Pilot','h13Section',
                                  'h13Check','h13Blockers','deliveryBlocked')) for k in trial),'diagnostic or blocked')
    # Independent expectations from the twelve-hole model, including the
    # two drill points and conical shoulder. A gage depth is not the apex.
    expected_segments=('H01,1,T,0/H02,1,B,8/H03,2,B,5.596558/H04,2,T,0/H05,2,T,0/H06,2,T,0/'
                       'H07,3,T,0/H08,1,T,0/H09,1,T,0/H10,1,T,0/H11,2,B,1.446342/H12,4,B,3.596558')
    require(trial.get('h13Segments')==expected_segments,'wall segments and remaining material')
    right_column(trial.get('h13ViewBoxesMm'))
    rims=[xy.replace('_',',')+','+profile.split()[1].split('>')[0] for xy,profile in AXES.items()]
    require(sorted(trial.get('h13CalloutRims','').split('/'))==sorted(rims),'one outer rim per hole')
    hashes=[trial.get(k,'') for k in hash_keys]
    require(all(isinstance(v,str) and re.fullmatch('[a-f0-9]{64}',v) for v in hashes)
            and len(set(hashes))==len(hash_keys),'input and output identities')


def check_page(info):
    size=re.search(r'^Page size:\s+([\d.]+) x ([\d.]+) pts',info,re.M)
    require(re.search(r'^Pages:\s+1\s*$',info,re.M) and re.search(r'^Page rot:\s+0\s*$',info,re.M)
            and size and all(abs(float(actual)*25.4/72-mm)<.2 for actual,mm in zip(size.groups(),(420,297))),
            'one A3 landscape sheet')


def collect(stage,out,mode='engh13part'):
    from check_engineer import verify_product
    require(mode in ENTRIES and out.name==mode,'H13 result directory')
    raw=(out/'result.json').read_bytes()
    data=json.loads(raw)
    run=data.get('runId','')
    require(re.fullmatch('[a-f0-9]{32}',run),'run id')
    folder=Path('reports/runs')/(mode+'-'+run)
    markers=[s for s in (out/'controller.log').read_text().splitlines() if s.startswith('Trial evidence:')]
    require(markers==['Trial evidence: '+str(folder)] and
            (Path(__file__).resolve().parents[1]/folder/'output.log').read_bytes()==raw,'run evidence')
    verify_product(data,mode,sha256((stage/'SWPlateAssistant.dll').read_bytes()).hexdigest().upper())
    require(data['templateHash']==sha256((stage/'templates.json').read_bytes()).hexdigest().upper(),'template mismatch')
    pin=os.environ.get('SW_H13_PROFILE_SHA256','').upper()
    require(data['h13Template']['config']==(pin or data['templateHash']) and
            data['h13Template']['source']==('configured' if pin else 'factory'),'requested profile')
    trial=data['trial']
    fixture=trial['fixtureId']
    dest=out/fixture
    require(not os.path.lexists(dest),'existing evidence')
    stem='demo-复核/demo-复核'
    files=[('demo.SLDPRT','partHash')]
    if mode=='engh13drawing':
        files.append(('demo.SLDDRW','h13InputSha256'))
    files.extend([(stem+'.SLDDRW','h13DrawingSha256'),(stem+'.pdf','h13PdfSha256')])
    with TemporaryDirectory(dir=out) as tmp:
        root=Path(tmp)/fixture
        (root/'demo-复核').mkdir(parents=True)
        for name,key in files:
            path=root/name
            subprocess.run(['scp','-q','-oBatchMode=yes','-oConnectTimeout=8',
                            f'win10:AppData/Local/SWOffline/fixtures/{fixture}/{name}',path],check=True,timeout=90)
            require(not path.is_symlink() and path.is_file() and path.stat().st_size>0 and
                    sha256(path.read_bytes()).hexdigest()==trial[key],key)
        check_page(subprocess.check_output(['pdfinfo',root/(stem+'.pdf')],env=dict(os.environ,LC_ALL='C'),
                                           text=True,errors='replace',timeout=15))
        root.rename(dest)
    # Keep the original files available for investigation even when the
    # delivered drawing violates a visual requirement.
    print('Installed H13 original files:',dest,flush=True)
    count=verify_pdf(dest/(stem+'.pdf'),trial,threads=True,callouts=True)
    print(count,'exterior PDF leader shafts and H01-H12 symbols and rows checked',flush=True)
    if not pin:
        raise SystemExit('Factory template. H13 four-corner acceptance FAILED.')
    print('Pinned four-corner format matched. Visual and print checks pending.')


if __name__=='__main__':
    import argparse
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stage', type=Path)
    parser.add_argument('out', type=Path)
    parser.add_argument('--mode', choices=ENTRIES, default='engh13part')
    args=parser.parse_args()
    collect(args.stage,args.out,args.mode)
