"""Recheck the installed assembly, controller run and both exported variants."""
import argparse
import hashlib
import json
import re
import subprocess
import tempfile
from pathlib import Path

from check_drawing import require
from check_engineer import verify_product
from check_window import verify, check_variant
from hole_preview import preview
from offline_host import host_alias

ROOT=Path(__file__).resolve().parents[1]


def inspect_session(data,mode,digest):
    require(mode in ('engpanel','engpartpanel'),'panel session')
    verify_product(data,mode,digest)
    return verify(data,mode)


def audit(mode,stage,out,fetch=False):
    raw=(out/'result.json').read_bytes()
    data=json.loads(raw.decode('utf-8-sig'))
    digest=hashlib.sha256((stage/'SWPlateAssistant.dll').read_bytes()).hexdigest().upper()
    fixture=inspect_session(data,mode,digest)
    run=data['runId']
    require(re.fullmatch('[0-9a-f]{32}',run),'run id')
    marker=f'Trial evidence: reports/runs/{mode}-{run}'
    markers=[s for s in (out/'controller.log').read_text().splitlines() if s.startswith('Trial evidence:')]
    require(markers==[marker],'controller identity')
    folder=ROOT/'reports'/'runs'/f'{mode}-{run}'
    require((folder/'output.log').read_bytes()==raw,'controller evidence')
    if fetch:
        require(host_alias()=='win10','Win10 only')
    with tempfile.TemporaryDirectory(dir=out) as tmp:
        for radius,name in [(4,'demo-复核/demo-复核.pdf'),(5,'window-R5.pdf')]:
            pdf=out/f'window-R{radius}.pdf'
            if fetch:
                require(not pdf.exists(),'output exists')
                source=f'win10:AppData/Local/SWOffline/fixtures/{fixture}/{name}'
                subprocess.run(['scp','-q','-o','BatchMode=yes',source,str(pdf)],check=True)
            check_variant(pdf,mode.removeprefix('eng'),radius,Path(tmp)/'check.svg')
            if fetch:
                preview(pdf)
    names=['result.json','controller.log','window-R4.pdf','window-R5.pdf']
    hashes={name:hashlib.sha256((out/name).read_bytes()).hexdigest() for name in names}
    manifest=''.join(hashes[name]+'  '+name+'\n' for name in names)
    if fetch:
        with (out/'SHA256SUMS').open('x') as f:
            f.write(manifest)
    else:
        require((out/'SHA256SUMS').read_text()==manifest,'changed panel archive')
    print('PASS installed',mode,'R4 and R5',out)
    return data,{name:hashes[name].upper()
                 for name in names if name.endswith('.pdf')}


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('mode',choices=('engpanel','engpartpanel'))
    parser.add_argument('stage',type=Path)
    parser.add_argument('out',type=Path)
    parser.add_argument('--fetch',action='store_true')
    audit(**vars(parser.parse_args()))
