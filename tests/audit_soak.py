"""Recheck an archived eight-hour run locally, without starting CAD."""
import argparse
import json
from datetime import datetime
from pathlib import Path
from check_drawing import require
from check_step_series import MODES, check
from check_views import check_gb_frame, check_sheet, words
from repeat_steps import PDFS, case_path


def audit(batch):
    state=json.loads((batch/'summary.json').read_bytes())
    require(state.get('status')=='passed' and state.get('current') is None
            and 'failure' not in state and 'reason' not in state,'unfinished or failed soak')
    modes=tuple(state['modes'])
    require(modes in (MODES,MODES+('stepexit',)),'unexpected mode coverage')
    start,deadline,end=[datetime.fromisoformat(state[k]) for k in ('startedAt','deadline','updatedAt')]
    require(all(t.tzinfo for t in (start,deadline,end)) and state['hours']==8
            and abs((deadline-start).total_seconds()-28800)<=1
            and state['elapsedSeconds']>=28800 and end>=deadline,'eight-hour window')
    count=state['passed']
    require(type(count) is int and count>=len(modes) and
            state['completedRounds']==count//len(modes),'round count')
    require(sum(d.is_dir() for d in batch.iterdir())==count,'case count')
    order=[]
    rows=[]
    files=[]
    for i in range(count):
        mode=modes[i%len(modes)]
        folder=batch/f'{1+i//len(modes):03}-{1+i%len(modes):02}-{mode}'
        run_id,raw=case_path(folder,batch.parent,mode)
        data=(folder/'result.json').read_bytes()
        require(not (folder/'failed-output.log').exists() and data==raw.read_bytes(),'raw evidence')
        row=json.loads(data.decode('utf-8-sig'))
        require(row['runId']==run_id and row['probeHash']==state['probeHash'],'case identity')
        require(start<=datetime.fromisoformat(row['startedAt']) and
                datetime.fromisoformat(row['finishedAt'])<=end,'case outside batch')
        order.append(mode)
        rows.append(row)
        expected=PDFS.get(mode,[])
        require(sorted(f.name for f in folder.glob('*.pdf'))==sorted(expected),'PDF set')
        files.extend(folder/name for name in expected)
    check(rows,order)
    for pdf in files:
        check_sheet(pdf,'stepped','12' if pdf.name.endswith('-12mm.pdf') else '8')
        check_gb_frame(words(pdf))
    return count,len(files)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('batch',type=Path)
    cases,pdfs=audit(parser.parse_args().batch)
    print(f'PASS eight-hour run, {cases} cases, {pdfs} PDFs')
