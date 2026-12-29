"""Eight-hour installed-product loop. Six installed sessions plus an isolated seven-hole probe per preflight and cycle."""
import argparse
from datetime import datetime, timedelta
from hashlib import sha256
import fcntl
import json
from pathlib import Path
import re
import subprocess
import tempfile
import time

from audit_installed import audit, candidate, timeline
from check_drawing import require
from offline_host import host_alias
from repeat_steps import ROOT

WINDOW=8*60*60


def stamp():
    return datetime.now().astimezone().isoformat()


def run_group(stage,log,restart):
    with log.open('x') as out:
        subprocess.run(['tests/run_installed.sh',str(stage)]+(['restart'] if restart else []),
                       cwd=ROOT,stdout=out,stderr=subprocess.STDOUT,check=True)
    return output_folder(stage,log)


def output_folder(stage,log):
    paths=re.findall(r'^Installed results: (.+)$',log.read_text(),re.M)
    require(len(paths)==1,'missing or duplicate group output')
    path=Path(paths[0])
    require(path.parent==stage and re.fullmatch('acceptance-[a-zA-Z0-9]{8}',path.name)
            and path.is_dir() and not path.is_symlink(),'group location')
    return path


def duration(rows):
    start=datetime.fromisoformat(rows[0]['startedAt'])
    end=datetime.fromisoformat(rows[-1]['finishedAt'])
    return (end-start).total_seconds()


def validate(rows,record,baseline):
    timeline(rows)
    require(all(record[k]==baseline[k] for k in ('package','product','probe')),'build changed')
    require(not any(r.get('recoveredController') for r in rows),'interrupted controller')
    require(len(record['pdfs'])==6,'missing delivery')


SCHEMA='installed6+bores-v1'


def bore_evidence(path,probe,live=False):
    from bore_archive import bindings, check_file, FILES
    from check_views import verify, check_neighbor, words, check_sheet
    if live:
        print(path.name,flush=True)
        with path.open('xb') as out:
            subprocess.run(['./sw.sh','bores'],cwd=ROOT,stdout=out,check=True)
        subprocess.run(['./sw.sh','remove'],cwd=ROOT,check=True)
        subprocess.run(['python3','tests/check_views.py','bores'],cwd=ROOT,check=True)
    raw=path.read_bytes()
    data=json.loads(raw)
    fixture=verify(data,'bores')
    keys=bindings(data,False)
    require(data['probeHash']==probe and data.get('closeMethod')=='SC_CLOSE' and
            (data.get('inputChanged') is False and 'inputPolicy' not in data or
            data.get('inputPolicy') == 'dedicated-win10' and 'inputChanged' not in data) and not data.get('recoveredController'),'probe or exit changed')
    run=ROOT/'reports'/'runs'/('bores-'+data['runId'])
    require((run/'output.log').read_bytes()==raw,'bores raw log changed')
    native=run/'native'
    files={}
    for key in keys:
        local=FILES[key][1]
        file=native/local
        files[local]=check_file(file,key,data,False)
        if not live:  # live capture already ran the same drawing checks
            if key in ('hitPdfHash','clearPdfHash'):
                check_neighbor(words(file),key=='hitPdfHash')
            elif key.endswith('PdfHash'):
                check_sheet(file,'bores5' if key=='afterPdfHash' else 'bores','8')
    digest=sha256(raw).hexdigest()
    require(json.loads((native/'manifest.json').read_bytes())==dict(
        runId=data['runId'],fixtureId=fixture,probeHash=probe,revision=data['revision'],
        entry='bores probe',sha256=files,logSha256=digest,snapshotHashesVerified=True,missing=[]),
        'bores manifest changed')
    return dict(runId=data['runId'],fixtureId=fixture,logSha256=digest,
                startedAt=data['startedAt'],finishedAt=data['finishedAt'])


def validate_bores(installed,bores):
    require(len(installed)==6*len(bores),'missing seventh session')
    ids={r['runId'] for r in installed}
    fixtures={r.get('trial',{}).get('fixtureId') for r in installed}
    for index,b in enumerate(bores,1):
        require(b['runId'] not in ids and b['fixtureId'] not in fixtures,'repeated bores run or fixture')
        ids.add(b['runId'])
        fixtures.add(b['fixtureId'])
        end=6*index
        start,finish=[datetime.fromisoformat(b[k]) for k in ('startedAt','finishedAt')]
        require(start.tzinfo and finish.tzinfo and
                datetime.fromisoformat(installed[end-1]['finishedAt'])<=start<finish and
                (end==len(installed) or finish<=datetime.fromisoformat(installed[end]['startedAt'])),
                'bores outside cycle')


def run(draw,restart=None):
    require(host_alias()=='win10','isolated host')
    stage=draw.resolve() if restart is None else draw.resolve().parent
    require(stage.parent==(ROOT/'reports').resolve(),'staging area')
    with (stage.parent/'repeat.lock').open('a') as lock:
        fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
        expected=None
        if restart is None:
            expected=candidate(stage)
            logs=Path(tempfile.mkdtemp(prefix='preflight-',dir=stage))
            print(logs,flush=True)
            draw=run_group(stage,logs/'draw.log',False)
            require(candidate(stage)==expected,'package changed before restart')
            restart=run_group(stage,logs/'restart.log',True)
        pre,baseline=audit(draw.resolve(),restart.resolve(),live=True)
        if expected is not None:
            require(expected==(baseline['product'],baseline['package']),'package changed during preflight')
        validate(pre,baseline,baseline)
        if expected is None:
            logs=Path(tempfile.mkdtemp(prefix='preflight-',dir=stage))
        initial=bore_evidence(logs/'bores.json',baseline['probe'],True)
        validate_bores(pre,[initial])
        require(candidate(stage)==(baseline['product'],baseline['package']),'package changed after bores')
        batch=Path(tempfile.mkdtemp(prefix='installed-series-',dir=stage))
        print(batch,flush=True)
        state=dict(status='running',start=stamp(),preflight=[draw.name,restart.name],
                   baseline=baseline,cycles=[],schema=SCHEMA,bores=[initial],probePreflight=logs.name)
        state['earliestEnd']=(datetime.fromisoformat(state['start'])+timedelta(seconds=WINDOW)).isoformat()
        print(f"预检通过，开始 {state['start']}，预计最早结束 {state['earliestEnd']}，到时完成当前整轮。"
              f"安装包 {baseline['package']}，DLL {baseline['product']}，探针 {baseline['probe']}。"
              "原六会话 engmenu engclose engholes engslots engsave engload，新增 bores 独立探针，"
              "检查七孔板、改模重开和四份 PDF。预检不计时。",flush=True)
        clock=time.monotonic()
        def save(**changes):
            state.update(changes,elapsed=int(time.monotonic()-clock),updated=stamp())
            tmp=batch/'summary.tmp'
            tmp.write_text(json.dumps(state,indent=2)+'\n')
            tmp.replace(batch/'summary.json')
        rows=[]
        try:
            while not rows or time.monotonic()-clock<WINDOW or duration(rows)<WINDOW:
                number=len(state['cycles'])+1
                groups=[]
                for part in ['draw','restart']:
                    key=f'{number:03}-{part}'
                    save(current=key)
                    print(key,flush=True)
                    require(candidate(stage)==(baseline['product'],baseline['package']),'package changed')
                    groups.append(run_group(stage,batch/(key+'.log'),part=='restart'))
                cycle,record=audit(*groups,live=True)
                rows.extend(cycle)
                validate(pre+rows,record,baseline)
                save(current=f'{number:03}-bores')
                bore=bore_evidence(batch/f'{number:03}-bores.json',baseline['probe'],True)
                validate_bores(pre+rows,state['bores']+[bore])
                require(candidate(stage)==(baseline['product'],baseline['package']),'package changed after bores')
                state['bores'].append(bore)
                state['cycles'].append(record)
                save(current=None)
            save(status='passed',current=None)
        except BaseException as ex:
            save(status='stopped',failure=type(ex).__name__)
            raise
    return batch


def recheck(batch):
    batch=batch.resolve()
    stage=batch.parent
    state=json.loads((batch/'summary.json').read_bytes())
    require(state['status']=='passed' and state['current'] is None and 'failure' not in state
            and state['elapsed']>=WINDOW and state['cycles'],'incomplete installed run')
    first,last=[datetime.fromisoformat(state[k]) for k in ('start','updated')]
    require(first.tzinfo and last.tzinfo and (last-first).total_seconds()>=WINDOW,'host duration')
    require(len(state['preflight'])==2 and all(re.fullmatch('acceptance-[a-zA-Z0-9]{8}',s)
            for s in state['preflight']),'preflight identifiers')
    pre,baseline=audit(*(stage/name for name in state['preflight']))
    require(baseline==state['baseline'],'preflight changed')
    rows=[]
    logs=[]
    for index,stored in enumerate(state['cycles'],1):
        pair=[batch/f'{index:03}-{part}.log' for part in ('draw','restart')]
        logs.extend(pair)
        cycle,record=audit(*(output_folder(stage,p) for p in pair))
        require(record==stored,'cycle changed')
        rows.extend(cycle)
        validate(pre+rows,record,baseline)
    require(set(logs)==set(batch.glob('*.log')),'unexpected groups')
    require(duration(rows)>=WINDOW and first<=datetime.fromisoformat(rows[0]['startedAt'])
            and last>=datetime.fromisoformat(rows[-1]['finishedAt']),'CAD duration')
    if 'schema' in state:
        require(state['schema']==SCHEMA and re.fullmatch('preflight-[a-zA-Z0-9_]{8}',state['probePreflight']),
                'bores schema or preflight folder')
        paths=[batch/f'{i:03}-bores.json' for i in range(1,len(state['cycles'])+1)]
        require(set(paths)==set(batch.glob('*-bores.json')),'bores group count')
        paths.insert(0,stage/state['probePreflight']/'bores.json')
        evidence=[bore_evidence(path,baseline['probe']) for path in paths]
        require(evidence==state['bores'] and datetime.fromisoformat(evidence[0]['finishedAt'])<=first and
                datetime.fromisoformat(evidence[-1]['finishedAt'])<=last,'bores evidence changed or out of bounds')
        validate_bores(pre+rows,evidence)
        print('PASS bores probe sessions (excluding preflight):',len(evidence)-1)
    else:
        require('bores' not in state and 'probePreflight' not in state and not list(batch.glob('*-bores.json')),
                'missing bores schema')
        print('Historical six-session coverage only, no bores')
    return len(rows)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    actions=parser.add_mutually_exclusive_group(required=True)
    actions.add_argument('--fresh',type=Path,metavar='STAGE',help='Run new draw and restart checks under the series lock')
    actions.add_argument('--run',nargs=2,type=Path,metavar=('DRAW','RESTART'))
    actions.add_argument('--audit',type=Path)
    args=parser.parse_args()
    batch=run(args.fresh) if args.fresh else run(*args.run) if args.run else args.audit
    print('PASS installed series, sessions:',recheck(batch))
