"""Eight-hour installed-product loop. Require a verified six-session preflight."""
import argparse
from datetime import datetime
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
        batch=Path(tempfile.mkdtemp(prefix='installed-series-',dir=stage))
        print(batch,flush=True)
        state=dict(status='running',start=stamp(),preflight=[draw.name,restart.name],
                   baseline=baseline,cycles=[])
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
