"""Collect the single-format assembly trial after the installed desktop has exited."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys

from check_drawing import require
from check_engineer import verify_product
from check_installed_h07 import check_pdf


def collect(out):
    stage=out.parent.parent
    raw=(out/'result.json').read_bytes()
    data=json.loads(raw)
    def digest(path):
        return hashlib.sha256(path.read_bytes()).hexdigest()
    verify_product(data,'engassembly',digest(stage/'SWPlateAssistant.dll').upper())
    trial=data['trial']
    require((Path('reports/runs')/('engassembly-'+data['runId'])/'output.log').read_bytes()==raw
            and digest(stage/'templates.json').upper()==data['templateHash'],'session identity')
    root=out/trial['fixtureId']
    root.mkdir()
    leaf=trial['assemblyLeaf']
    files={'demo.SLDPRT':'partHash','pair.SLDASM':'assemblyHash',f'{leaf}/{leaf}.pdf':'assemblyPdfSha256'}
    (root/leaf).mkdir()
    for name,key in files.items():
        subprocess.run(['scp','-q','-oBatchMode=yes','-oConnectTimeout=8',
                        f'win10:AppData/Local/SWOffline/fixtures/{root.name}/{name}',root/name],
                       check=True,timeout=90)
        require(digest(root/name)==trial[key],key)
    check_pdf((root/leaf/(leaf+'.pdf')).read_bytes())
    print('PASS selected component, duplicate instance, part properties, PDF only',root)


if __name__=='__main__':
    collect(Path(sys.argv[1]))
