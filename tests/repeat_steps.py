"""Repeat bounded, serial Host-only trials. Never force close or retry."""
import argparse
import fcntl
import json
import time
from datetime import datetime
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
from check_drawing import require
from check_step_series import check, MODES
from check_views import CONTROLS, STEP_MODES

ROOT=Path(__file__).resolve().parents[1]
PDFS={'stepexit':['stepexit.pdf','stepexit-12mm.pdf'],'stepreopen':['stepreopen.pdf'],'stepped':['stepped.pdf','stepped-12mm.pdf']}


def run_one(mode,folder):
    with (folder/'controller.log').open('x') as log:
        subprocess.run(['tests/run_plate.sh',mode],cwd=ROOT,stdout=log,
                       stderr=subprocess.STDOUT,check=True)


def case_path(folder,reports,mode):
    log=(folder/'controller.log').read_text(errors='replace')
    ids=re.findall(r'^Trial evidence: reports/runs/'+re.escape(mode)+r'-([0-9a-f]{32})\s*$',log,re.M)
    require(len(ids)==1,'missing unique evidence')
    return ids[0],reports/'runs'/(mode+'-'+ids[0])/'output.log'


def capture_failure(folder,reports,mode):
    """Keep raw output, even on truncation. Never promote a failed trial."""
    try:
        run_id,path=case_path(folder,reports,mode)
        raw=path.read_bytes()
        (folder/'failed-output.log').write_bytes(raw)
        record=json.loads(raw.decode('utf-8-sig'))
        require(record.get('runId')==run_id and record.get('mode')==mode,'wrong report')
        return {key:record[key] for key in ('runId','failedAt','eventCheck','faults',
                'remaining','monitorPids','monitorsBefore','probeCleanup','beforeClose','beforeUnload','exitCode','probeHash') if key in record}
    except (OSError,ValueError,AttributeError):
        return {'evidence':'incomplete'}


def now():
    return datetime.now().astimezone().isoformat(timespec='seconds')


def repeat(rounds,modes,root=ROOT,execute=run_one,*,hours=None,binary=None,clock=time.monotonic):
    if hours is None:
        require(type(rounds) is int and rounds>0,'rounds')
    else:
        require(rounds is None and type(hours) is int and hours>0,'hours')
    require(modes and all(m in CONTROLS+STEP_MODES for m in modes),'test modes')
    reports=root/'reports'
    reports.mkdir(exist_ok=True)
    with (reports/'repeat.lock').open('a') as lock:
        fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
        batch=Path(tempfile.mkdtemp(prefix='series-',dir=reports))
        print(batch,flush=True)
        records=[]
        order=[]
        start=clock()
        state=dict(status='running',startedAt=now(),rounds=rounds,hours=hours,
                   modes=modes,passed=0,completedRounds=0,probeHash=binary)
        if hours:
            state['deadline']=datetime.fromtimestamp(time.time()+hours*3600).astimezone().isoformat(timespec='seconds')
        def update(**values):
            state.update(values,updatedAt=now(),elapsedSeconds=int(clock()-start))
            tmp=batch/'summary.tmp'
            tmp.write_text(json.dumps(state,indent=2)+'\n')
            tmp.replace(batch/'summary.json')
        try:
            n=0
            while hours or n<rounds:
                n+=1
                for index,mode in enumerate(modes,1):
                    if hours and clock()-start>=hours*3600:
                        require(records,'empty run')
                        update(status='passed',current=None)
                        return batch
                    folder=batch/f'{n:03}-{index:02}-{mode}'
                    folder.mkdir()
                    update(current=folder.name)
                    print(folder.name,flush=True)
                    try:
                        execute(mode,folder)
                    except subprocess.CalledProcessError:
                        update(failure=capture_failure(folder,reports,mode))
                        raise
                    run_id,raw=case_path(folder,reports,mode)
                    data=raw.read_bytes()
                    require(data==(reports/(mode+'.log')).read_bytes(),'mismatched latest report')
                    (folder/'result.json').write_bytes(data)
                    record=json.loads(data.decode('utf-8-sig'))
                    require(record['runId']==run_id,'wrong run')
                    if binary:
                        require(record.get('probeHash')==binary,'unapproved probe binary')
                    if not records:
                        state['probeHash']=record.get('probeHash')
                    records.append(record)
                    order.append(mode)
                    check(records,order)
                    for file in PDFS.get(mode,[]):
                        shutil.copyfile(reports/file,folder/file)
                    update(passed=len(records),completedRounds=len(records)//len(modes))
        except BaseException as exc:
            update(status='stopped',reason=type(exc).__name__)
            raise
        update(status='passed')
        return batch


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('rounds',type=int,nargs='?',help='round count or use --hours')
    parser.add_argument('--hours',type=int)
    parser.add_argument('--binary')
    parser.add_argument('--compare-unload',action='store_true',help='include both host and explicit unload after thickness change')
    parser.add_argument('modes',nargs='*',help='default: '+' '.join(MODES))
    args=parser.parse_args()
    if args.compare_unload and args.modes:
        parser.error('choose either --compare-unload or explicit modes')
    modes=MODES+('stepexit',) if args.compare_unload else args.modes or MODES
    repeat(args.rounds,modes,hours=args.hours,binary=args.binary)
