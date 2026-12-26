"""Verify native hole callouts, repeat execution and a shared-coordinate model change."""
import json
from pathlib import Path
import re
import subprocess
from offline_host import host_alias
import tempfile

from check_drawing import require
from check_mixed import check_pdf


def check(report):
    require(report['mode']=='holes' and report['status']=='passed' and report['phase']=='done'
            and report['revision']=='29.5.1','session')
    for field in ('loaded','unloaded','exitRequested','closed','exitOk'):
        require(report[field] is True,field)
    for key in ('exitCode','remaining','loadCode','unloadCode'):
        require(type(report[key]) is int and report[key]==0,key)
    require(report['errorReport'] is False and report['observationSeconds']>=10,'monitor')
    t=report['trial']
    for key,value in {'stage':'passed','beforeDatum':'unchanged','draftDimensions':'18',
                      'existingOutput':'protected','draftPair':'saved','draftSource':'unchanged',
                      'draftReopen':'18','notesRerun':'unchanged','countChange':'6->7 rejected',
                      'changedDrawing':'unchanged'}.items():
        require(t[key]==value,key)
    require(re.fullmatch('[0-9a-f]{32}',t['fixtureId']),'fixture id')
    return t['fixtureId']


if __name__=='__main__':
    folder=Path(__file__).resolve().parents[1]/'reports'
    fixture=check(json.loads((folder/'holes.log').read_text(encoding='utf-8-sig')))
    with tempfile.TemporaryDirectory(dir=folder) as tmp:
        dest=Path(tmp)/'holes.pdf'
        source=f'{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}/demo-复核/demo-复核.pdf'
        subprocess.run(['scp','-q','-o','BatchMode=yes',source,str(dest)],check=True)
        check_pdf(dest)
        dest.replace(folder/'holes.pdf')
    print('PASS: menu export with two through callouts, repeat, changed quantity rejection')
