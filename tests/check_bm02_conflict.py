"""TC-ERR-02. Verify a located H20 and archive the only permitted file, the source."""
from hashlib import sha256
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory

from check_drawing import require
from offline_host import host_alias

ROOT=Path(__file__).resolve().parents[1]
MODE='engbm02conflict'
SOURCE='demo.SLDPRT'
EXPECTED=dict(stage='passed',entryPoint='SLDPRT',bm02ConflictInput='35/30/20/M12',
              bm02DatumPrompt='verified',bm02ConflictCode='H20',bm02ConflictSite='35/30',
              bm02ConflictDelivery='none',bm02ConflictDocuments='1',bm02Source='unchanged')


def verify_conflict(data):
    # Called after the shared installed-product, explicit unload and exit checks.
    from installed_report import instant, measurements
    trial=data['trial']
    require(data['mode']==MODE and data.get('bm02ConflictVerified') is True and
            data.get('inputPolicy')=='dedicated-win10' and data.get('moduleBeforeLoad') is False and
            data.get('frameReady') is True and data.get('closeMethod')=='WM_CLOSE' and
            type(data['monitorsBefore']) is int and all(type(data.get(k)) is int and data[k]>0
            for k in ('session','process')),'BM-02 dedicated conflict session')
    require(not any(k in data for k in ('inputChanged','beforeRegister','registerRequestedAt','registeredAt',
                    'failedAt','closeError','releaseError','recoveredController','profileHash','hostUnload')),
            'BM-02 unexpected session evidence')
    require(not any(k!='bm02ConflictVerified' and re.match(r'(?:bm|h)\d|draft|delivery|.*(?:FilesVerified|Sha256)$',
                    k,re.I) for k in data),'BM-02 foreign delivery evidence')
    for k in ('templateHash','probeHash'):
        require(isinstance(data.get(k),str) and re.fullmatch('[A-F0-9]{64}',data[k]),k)
    for row,k in ((data,'runId'),(trial,'fixtureId'),(trial,'partHash')):
        size=64 if k=='partHash' else 32
        require(isinstance(row.get(k),str) and re.fullmatch('[a-f0-9]{%d}'%size,row[k]),k)
    require(data['runId']!=trial['fixtureId'],'BM-02 run and fixture must differ')
    require(set(trial)==set(EXPECTED)|{'commandIds','fixtureId','partHash'},'BM-02 unexpected conflict fields')
    for key,value in EXPECTED.items():
        require(trial[key]==value,key)
    try:
        measurements(data)
        times=[instant(data[k]) for k in ('startedAt','trialEnded','unloadedAt','detachedAt',
                                          'closeRequestedAt','observedAt','finishedAt')]
        require(times==sorted(times) and data['monitorSamples'][0]['pid']!=data['process'],
                'BM-02 conflict monitor or shutdown order')
    except (TypeError,KeyError,IndexError,OverflowError) as error:
        raise ValueError('BM-02 incomplete session evidence') from error


def read(path):
    require(path.is_file() and not path.is_symlink() and path.stat().st_size>0,'BM-02 missing or redirected '+path.name)
    return path.read_bytes()


def unique(pairs):
    require(len({k.casefold() for k,_ in pairs})==len(pairs),'BM-02 duplicate receipt key')
    return dict(pairs)


def check_source(folder,expected):
    require(folder.is_dir() and not folder.is_symlink() and {p.name for p in folder.iterdir()}=={SOURCE},
            'BM-02 conflict requires source only')
    require(sha256(read(folder/SOURCE)).hexdigest()==expected,'BM-02 changed source')


def audit(stage,out,fetch=False):
    from audit_installed import candidate
    from check_engineer import verify_product
    require(host_alias()=='win10' and out.name==MODE and out.is_dir() and not out.is_symlink() and
            out.parent.parent.samefile(stage),'BM-02 conflict target')
    raw=read(out/'result.json')
    data=json.loads(raw,object_pairs_hook=unique)
    digest,_=candidate(stage)
    verify_product(data,MODE,digest)
    require(data['templateHash']==sha256(read(stage/'templates.json')).hexdigest().upper(),'BM-02 conflict template')
    run=Path('reports/runs')/(MODE+'-'+data['runId'])
    require(read(out/'controller.log')==('Trial evidence: '+str(run)+'\n').encode()+raw and
            read(ROOT/run/'output.log')==raw,'BM-02 conflict raw receipt')
    trial=data['trial']
    fixture=trial['fixtureId']
    dest=out/fixture
    expected={'controller.log','result.json'}
    if not fetch:
        expected.add(fixture)
    require({f.name for f in out.iterdir()}==expected,'BM-02 conflict archive layout')
    if fetch:
        with TemporaryDirectory(dir=out) as tmp:
            folder=Path(tmp)/fixture
            folder.mkdir()
            subprocess.run(['scp','-q','-oBatchMode=yes','-oConnectTimeout=8',
                            f'win10:AppData/Local/SWOffline/fixtures/{fixture}/{SOURCE}',folder/SOURCE],
                           timeout=90,check=True)
            check_source(folder,trial['partHash'])
            require(not os.path.lexists(dest),'BM-02 existing conflict source')
            folder.rename(dest)
    check_source(dest,trial['partHash'])
    return dest/SOURCE


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stage',type=Path)
    parser.add_argument('out',type=Path)
    parser.add_argument('--fetch',action='store_true')
    args=parser.parse_args()
    print('TC-ERR-02 H20 at X35 Y30, no drawing delivered. Verified original:',audit(args.stage,args.out,args.fetch))
