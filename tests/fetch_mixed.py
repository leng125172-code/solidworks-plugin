"""A coordinate-only preview has no deliverable. Fetch the separate synthetic control only."""
from pathlib import Path
from tempfile import TemporaryDirectory
import argparse
import json
import re
import subprocess
from offline_host import host_alias

from check_mixed import check_report
from check_holes import check_sheet


def fetch(mode='mixed'):
    reports = Path(__file__).resolve().parents[1] / 'reports'
    data = json.loads((reports / (mode+'.log')).read_text(encoding='utf-8-sig'))
    check_report(data,mode)
    fixture = data['trial']['fixtureId']
    if not re.fullmatch('[0-9a-f]{32}', fixture):
        raise ValueError('invalid fixture')
    if mode=='draftonly':
        return
    root = f'{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}'
    with TemporaryDirectory(dir=reports) as tmp:
        dest=Path(tmp)/'combined.pdf'
        subprocess.run(['scp','-q','-o','BatchMode=yes',f'{root}/combined.pdf',str(dest)],check=True)
        check_sheet(dest,existing=True)
        dest.replace(reports/dest.name)


if __name__ == '__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('mode',nargs='?',choices=('mixed','draftonly'),default='mixed')
    fetch(parser.parse_args().mode)
