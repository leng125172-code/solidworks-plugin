"""Require native repair, stable review, cancellation, and duplicate-span rejection."""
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
            t.get('gapOutput')=='3-discarded-1-blocked-no-delivery' and
            t.get('gapEntry')=='SLDDRW-menu' and t.get('beforeDatum')=='unchanged','coordinate fixture')
    require(t.get('gapDuplicate')=='C02-X' and t.get('gapDuplicateSource')=='unchanged-retry','duplicate span')
    for key,expected in dict(gapX='repaired-X-30',gapY='repaired-Y-35',gapPair='repaired-X-25-40').items():
        require(t.get(key)==expected and t.get(key+'Source')=='unchanged-retry' and
                t.get(key+'Preserved')==('14' if key=='gapPair' else '15') and
                t.get(key+'ValuesX')=='0,20,25,30,35,40,45,80' and
                t.get(key+'ValuesY')=='0,20,25,30,35,40,45,50' and
                t.get(key+'Review')=='references-checked-stable-discarded',key)


if __name__=='__main__':
    verify(json.loads(Path('reports/coordgap.log').read_bytes()))
    print('PASS: X, Y and double omission repaired then discarded, conflicting span blocked')
