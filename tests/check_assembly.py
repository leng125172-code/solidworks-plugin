"""Collect the single-format assembly trial after the installed desktop has exited."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys

from check_drawing import require
from check_engineer import verify_product
from check_installed_h07 import check_pdf
from h13_threads import pdf_words


def verify_assembly_title(words):
    # The two cells belong to the synthetic GB-A3 profile. Poppler uses
    # millimetres from the top, the configuration uses the lower left.
    for expected,low,high in [('DEMO-001',19.5,27.5),('自建样板',29,47)]:
        hits=[box for word,box in words if word==expected]
        require(len(hits)==1 and 361<=hits[0][0]<hits[0][2]<=409 and
                297-high<=hits[0][1]<hits[0][3]<=297-low,'assembly title cell '+expected)
    require('图样代号' not in ''.join(word for word,_ in words),'unresolved title placeholder')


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
    files={'used-profile.json':'assemblyProfileSha256','demo.SLDPRT':'partHash','pair.SLDASM':'assemblyHash',f'{leaf}/{leaf}.pdf':'assemblyPdfSha256'}
    (root/leaf).mkdir()
    for name,key in files.items():
        subprocess.run(['scp','-q','-oBatchMode=yes','-oConnectTimeout=8',
                        f'win10:AppData/Local/SWOffline/fixtures/{root.name}/{name}',root/name],
                       check=True,timeout=90)
        require(digest(root/name)==trial[key],key)
    profile=json.loads((root/'used-profile.json').read_bytes())
    active,=[p for p in profile['profiles'] if p['name']==profile['default']]
    field,=active['fields']
    require(active['name']=='GB-A3' and field['target']=='图样代号' and field['property']=='图号/规格',
            'assembly profile mapping')
    pdf=(root/leaf/(leaf+'.pdf')).read_bytes()
    check_pdf(pdf)
    verify_assembly_title(pdf_words(pdf))
    print('PASS selected component, duplicate instance, part properties, PDF only',root)


if __name__=='__main__':
    collect(Path(sys.argv[1]))
