"""Check native menu rejection, rollback and zero output on partial coordinate groups."""
import json
from pathlib import Path
import re

from check_drawing import require
from check_mixed import check_shutdown


def verify(report,mode='coordgap'):
    require(mode in ('coordgap','engcoordgap') and report.get('mode')==mode and report.get('revision')=='29.5.1' and
            report.get('phase')=='done' and report.get('status')=='passed','coordinate session')
    check_shutdown(report)
    require(report.get('gapInputsOnly') is True and report.get('probeCleanup') is True and
            report.get('monitorPids')==[] and report.get('monitorsBefore')==0 and
            0<=report.get('monitorCorePercent',-1)<50,'coordinate cleanup')
    t=report['trial']
    require(re.fullmatch('[0-9a-f]{32}',t.get('fixtureId','')) and t.get('stage')=='passed' and
            t.get('gapOutput')=='no-delivery' and t.get('beforeDatum')=='unchanged','coordinate fixture')
    for key,expected in dict(gapX='C01-30mm',gapY='C01-35mm',gapPair='C01-25-40mm',gapDuplicate='C02-X').items():
        require(t.get(key)==expected and t.get(key+'Source')=='unchanged-retry',key)


if __name__=='__main__':
    verify(json.loads(Path('reports/coordgap.log').read_bytes()))
    print('PASS: X, Y, double omission and conflicting span rejected without delivery')
