"""Copy only both synthetic PDFs for the exact successful local mixed run."""
from pathlib import Path
from tempfile import TemporaryDirectory
import json
import re
import subprocess

from check_mixed import check_report, check_pdf


def fetch():
    reports = Path(__file__).resolve().parents[1] / 'reports'
    data = json.loads((reports / 'mixed.log').read_text(encoding='utf-8-sig'))
    check_report(data)
    fixture = data['trial']['fixtureId']
    if not re.fullmatch('[0-9a-f]{32}', fixture):
        raise ValueError('invalid fixture')
    root = f'win11:AppData/Local/SWOffline/fixtures/{fixture}'
    with TemporaryDirectory(dir=reports) as tmp:
        for remote, local, notes in [('combined.pdf', 'combined.pdf', True),
                                      ('demo-复核/demo-复核.pdf', 'draft.pdf', False)]:
            dest = Path(tmp) / local
            subprocess.run(['scp', '-q', '-o', 'BatchMode=yes', f'{root}/{remote}', str(dest)],
                           check=True)
            check_pdf(dest, notes, menu=local=='draft.pdf')
        for local in ['draft.pdf', 'combined.pdf']:
            (Path(tmp) / local).replace(reports / local)


if __name__ == '__main__':
    fetch()
