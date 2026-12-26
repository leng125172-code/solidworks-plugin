"""Copy only both synthetic PDFs for the exact successful local mixed run."""
from pathlib import Path
from tempfile import TemporaryDirectory
import argparse
import json
import re
import subprocess
from offline_host import host_alias

from check_mixed import check_report, check_pdf


def fetch(mode='mixed'):
    reports = Path(__file__).resolve().parents[1] / 'reports'
    data = json.loads((reports / (mode+'.log')).read_text(encoding='utf-8-sig'))
    check_report(data,mode)
    fixture = data['trial']['fixtureId']
    if not re.fullmatch('[0-9a-f]{32}', fixture):
        raise ValueError('invalid fixture')
    root = f'{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}'
    with TemporaryDirectory(dir=reports) as tmp:
        files=[('demo-复核/demo-复核.pdf','draft.pdf' if mode=='mixed' else 'draftonly.pdf',False)]
        if mode=='mixed':
            files.append(('combined.pdf','combined.pdf',True))
        for remote,local,notes in files:
            dest = Path(tmp) / local
            subprocess.run(['scp', '-q', '-o', 'BatchMode=yes', f'{root}/{remote}', str(dest)],
                           check=True)
            check_pdf(dest, notes, menu=not notes)
        for _,local,_ in files:
            (Path(tmp) / local).replace(reports / local)


if __name__ == '__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('mode',nargs='?',choices=('mixed','draftonly'),default='mixed')
    fetch(parser.parse_args().mode)
