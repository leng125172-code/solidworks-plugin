"""Bind a model-change check to an installed H13 delivery, without exporting another drawing."""
import argparse
from datetime import datetime
from hashlib import sha256
import json
from pathlib import Path
import re

from check_drawing import require
from check_engineer import verify_product
from check_h13_pair import ROOT, load_delivery
from check_installed_h13 import ENTRIES
from offline_host import host_alias

MODE='engh13change'
ORIGINALS=('partHash','h13DrawingSha256','h13PdfSha256')


def pin_bytes(origin):
    trial=origin['trial']
    return ('\n'.join([trial['fixtureId'],*(trial[k] for k in ORIGINALS),
                       origin['engineerHash'].lower()])+'\n').encode('ascii')


def source(folder):
    require(folder.name in ENTRIES and host_alias()=='win10','installed H13 source on Win10')
    origin,_,_=load_delivery(folder,folder.name)
    return origin


def read_file(path):
    require(path.is_file() and not path.is_symlink() and path.stat().st_size>0,'missing or redirected evidence')
    return path.read_bytes()


def pin(folder):
    payload=pin_bytes(source(folder))
    path=folder/'H13.change'
    # A repeated request must never overwrite a different source or follow a symlink.
    if not path.exists():
        with path.open('xb') as stream:
            stream.write(payload)
    require(read_file(path)==payload,'different H13 pin')
    print('Verified original delivery:',path)


def verify_change(data):
    """Mode-specific checks called by check_engineer.verify_product after its session checks."""
    trial=data['trial']
    require(data['mode']==MODE and data.get('h13FilesVerified') is True and
            data.get('closeMethod')=='WM_CLOSE' and data.get('moduleBeforeLoad') is False and
            not any(k in data for k in ('beforeRegister','registerRequestedAt','registeredAt','inputChanged','failedAt')),
            'installed H13 change session')
    require(data.get('inputPolicy')=='dedicated-win10','dedicated Win10')
    times=[datetime.fromisoformat(data[k]) for k in
           ('startedAt','trialEnded','unloadedAt','detachedAt','closeRequestedAt','observedAt','finishedAt')]
    require(all(t.tzinfo is not None for t in times) and times==sorted(times),'change exit timeline')
    require(all(re.fullmatch('[A-F0-9]{64}',data.get(k,'')) for k in ('templateHash','probeHash')),
            'change configuration and controller')
    selection=data.get('h13Template')
    require(isinstance(selection,dict) and selection.get('source') in ('factory','configured') and
            all(re.fullmatch('[A-F0-9]{64}',selection.get(k,'')) for k in ('config','format','drawing')) and
            (selection['source']=='factory')==(selection['config']==data['templateHash']) and
            all(selection[k]==trial.get('h13Template_'+k) for k in ('source','config','format','drawing')),
            'reopened template')
    ids=[trial.get(k,'') for k in ('h13Origin','fixtureId')]
    require(all(re.fullmatch('[a-f0-9]{32}',v) for v in ids) and ids[0]!=ids[1],'isolated change fixture')
    hashes=[trial.get(k,'') for k in (*ORIGINALS,'h13ChangedSha256')]
    require(all(re.fullmatch('[a-f0-9]{64}',v) for v in hashes) and len(set(hashes))==4,'change hashes')
    polls=trial.get('h13ReviewPolls')
    require(isinstance(polls,str) and re.fullmatch('[1-9][0-9]{0,2}',polls) and int(polls)<=400
            and 'h13Retained' not in trial,'installed review completion')
    expected=dict(entryPoint='SLDDRW',h13Before='5/5',h13After='6/5',h13Callouts='6/5',
                  h13Stale='review-H20',h13ReviewReturned='idle',h13Source='unchanged',h13Dimensions='23/1/0')
    for key,value in expected.items():
        require(trial.get(key)==value,key)
    require(not any(k.startswith(('h13Preview','h13Pilot','h13Auxiliary','h13Section','h13Delivery','draftPair'))
                    for k in trial),'unexpected export')


def verify(folder,result):
    origin=source(folder)
    require(read_file(folder/'H13.change')==pin_bytes(origin),'wrong H13 pin')
    require(result.is_dir() and not result.is_symlink() and result.resolve()!=folder.resolve(),'result directory')
    raw=read_file(result/'result.json')
    data=json.loads(raw)
    run=data['runId']
    require(re.fullmatch('[a-f0-9]{32}',run) and run!=origin['runId'],'change run')
    log=Path('reports/runs')/(MODE+'-'+run)
    markers=[line for line in read_file(result/'controller.log').decode().splitlines()
             if line.startswith('Trial evidence:')]
    require(markers==['Trial evidence: '+str(log)] and not (ROOT/log).is_symlink() and
            raw==read_file(ROOT/log/'output.log'),'unverified change log')
    verify_product(data,MODE,origin['engineerHash'])
    require(datetime.fromisoformat(origin['finishedAt'])<=datetime.fromisoformat(data['startedAt']),
            'change predates delivery')
    for key in ('templateHash','h13Template','revision'):
        require(data[key]==origin[key],key)
    trial=data['trial']
    require(trial['h13Origin']==origin['trial']['fixtureId'],'wrong source fixture')
    for key in ORIGINALS:
        require(trial[key]==origin['trial'][key],key)
    for name,key in [('demo.SLDPRT','h13ChangedSha256'),('demo-复核.SLDDRW','h13DrawingSha256')]:
        require(sha256(read_file(result/name)).hexdigest()==trial[key],name)
    print('PASS H04/H05 depths and callouts 5/5 -> 6/5, stale schedule reported by review (H20), unchanged drawing:',run)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('existing_dir',type=Path)
    actions=parser.add_mutually_exclusive_group(required=True)
    actions.add_argument('--pin',action='store_true')
    actions.add_argument('--result',type=Path)
    args=parser.parse_args()
    if args.pin:
        pin(args.existing_dir)
    else:
        verify(args.existing_dir,args.result)
