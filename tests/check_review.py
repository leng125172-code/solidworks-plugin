"""Check the real command-dispatch trial, including both dialog paths."""
import json
from pathlib import Path
import sys
from check_drawing import require


def check(r):
    require(r['mode']=='review' and r['status']=='passed' and r['phase']=='done'
            and r['revision']=='29.5.1', 'session')
    for key in ('exitCode','loadCode','unloadCode','remaining'):
        require(type(r[key]) is int and r[key]==0,key)
    for key in ('loaded','unloaded','closed','exitRequested','exitOk'):
        require(r[key] is True,key)
    require(r['errorReport'] is False and r['observationSeconds']>=10,'monitor')
    for key, value in {'stage':'passed','collisions':'5','dismiss':'unchanged','selected':'2',
                       'pair':'matched','readonly':'yes','profiles':'3',
                       'settingsCancel':'unchanged'}.items():
        require(r['trial'][key]==value,key)


if __name__=='__main__':
    check(json.loads(Path(sys.argv[1]).read_text(encoding='utf-8-sig')))
    print('PASS: dismiss, locate exact pair, save profile, cancel second edit, normal exit')
