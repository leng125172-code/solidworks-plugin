"""Validate distinct, ordered offline runs of one probe binary."""
import json
import re
from datetime import datetime
from pathlib import Path
from check_drawing import require
from check_views import verify

MODES=('stepdrain','steppreview','stepreopen','stepped')


def check(records,modes=MODES):
    require(records and len(records)==len(modes),'incomplete series')
    binary=records[0].get('probeHash','')
    require(re.fullmatch('[A-Fa-f0-9]{64}',binary),'probe hash')
    previous=None
    fixtures=set()
    runs=set()
    for mode,report in zip(modes,records):
        require(type(report.get('monitorsBefore')) is int and report['monitorsBefore']==0
                and report.get('monitorPids')==[] and report.get('probeCleanup') is True,
                'missing or failed process and registration cleanup')
        fixture=verify(report,mode)
        require(report.get('probeHash')==binary,'mixed binaries')
        run=report.get('runId','')
        require(re.fullmatch('[a-f0-9]{32}',run) and run not in runs,'run ID')
        require(fixture not in fixtures,'fixture reuse')
        start=datetime.fromisoformat(report['startedAt'])
        require(previous is None or start>previous,'overlap or stale evidence')
        previous=datetime.fromisoformat(report['finishedAt'])
        fixtures.add(fixture)
        runs.add(run)


if __name__=='__main__':
    folder=Path(__file__).resolve().parents[1]/'reports'
    check([json.loads((folder/(m+'.log')).read_text(encoding='utf-8-sig')) for m in MODES])
    print('PASS ordered shutdown series, same binary, independent fixtures')
