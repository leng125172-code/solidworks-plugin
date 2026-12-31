"""Compare two independent H13 menu deliveries without generating an extra file."""
from hashlib import sha256
from pathlib import Path
from zipfile import ZipFile
import argparse
import json
import os
import re
import subprocess

from check_drawing import require
from check_engineer import verify_product
from check_h13_leaders import verify_pdf
from check_installed_h13 import check_page

ROOT=Path(__file__).resolve().parents[1]


def load_delivery(folder, mode):
    require(folder.name==mode and not folder.is_symlink(), 'wrong delivery directory')
    stage=folder.parent.parent
    raw=(folder/'result.json').read_bytes()
    record=json.loads(raw)
    run=record['runId']
    require(re.fullmatch('[0-9a-f]{32}',run),'run ID')
    log=Path('reports/runs')/(mode+'-'+run)
    markers=[line for line in (folder/'controller.log').read_text().splitlines()
             if line.startswith('Trial evidence:')]
    require(markers==['Trial evidence: '+str(log)] and raw==(ROOT/log/'output.log').read_bytes(),
            'unverified run log')
    package=stage/'SWPlateAssistant-candidate.zip'
    with ZipFile(package) as archive:
        for name in ('SWPlateAssistant.dll','templates.json'):
            require(archive.namelist().count(name)==1 and archive.read(name)==(stage/name).read_bytes(),
                    'installed package mismatch')
    verify_product(record,mode,sha256((stage/'SWPlateAssistant.dll').read_bytes()).hexdigest().upper())
    require(record['templateHash']==sha256((stage/'templates.json').read_bytes()).hexdigest().upper(),
            'seed configuration')
    trial=record['trial']
    base=folder/trial['fixtureId']
    output=base/'demo-复核'
    require(not base.is_symlink() and not output.is_symlink(),'redirected fixture')
    for path,key in [(base/'demo.SLDPRT','partHash'),(output/'demo-复核.SLDDRW','h13DrawingSha256'),
                     (base/'demo.SLDDRW','h13InputSha256')]:
        if key=='h13InputSha256' and mode=='engh13part':
            continue
        require(not path.is_symlink() and sha256(path.read_bytes()).hexdigest()==trial[key],key)
    pdf=output/'demo-复核.pdf'
    require(not pdf.is_symlink(), 'redirected PDF')
    check_page(subprocess.check_output(['pdfinfo',pdf],env=dict(os.environ,LC_ALL='C'),text=True,timeout=15))
    verify_pdf(pdf,trial,threads=True,callouts=True)
    return record,sha256(package.read_bytes()).hexdigest(),pdf


def compare_records(first, second):
    require(first['mode']=='engh13part' and second['mode']=='engh13drawing','entry order')
    require(first['runId']!=second['runId'] and first['trial']['fixtureId']!=second['trial']['fixtureId'],
            'reused run or source directory')
    for field in ('engineerHash','h13Template','templateHash','revision'):
        require(first[field]==second[field],field)
    for field in ('partHash','h13ViewBoxesMm','h13Segments','h13CalloutRims','h13X','h13Y',
                  'h13HiddenViews','h13Dimensions','h13ThreadFirst','h13ReopenedThreadFirst'):
        require(first['trial'][field]==second['trial'][field],field)


def pixels(pdf, expected):
    # Compare the entire printed sheet, including the frame, without saving
    # an image. Differences in PDF creation timestamps do not change pixels.
    data=pdf.read_bytes()
    require(sha256(data).hexdigest()==expected,'PDF changed')
    image=subprocess.run(['pdftoppm','-singlefile','-r','300','-gray','-'],input=data,
                         stdout=subprocess.PIPE,check=True,timeout=60).stdout
    header=re.match(rb'P5\s+(\d+)\s+(\d+)\s+255\s',image)
    require(header and abs(int(header[1])-4961)<=2 and abs(int(header[2])-3508)<=2 and
            len(image)-header.end()==int(header[1])*int(header[2]),'A3 raster dimensions')
    return sha256(image).hexdigest()


def compare(part, drawing):
    a,pack_a,pdf_a=load_delivery(part,'engh13part')
    b,pack_b,pdf_b=load_delivery(drawing,'engh13drawing')
    require(pack_a==pack_b,'different packages')
    compare_records(a,b)
    print('Matching installed package, model, template, views, axes, bores and twelve callouts')
    for record,pdf in ((a,pdf_a),(b,pdf_b)):
        value=pixels(pdf,record['trial']['h13PdfSha256'])
        print(record['mode'],record['runId'],value)
        if record is a:
            reference=value
        else:
            require(value==reference,'300 dpi whole-sheet pixels differ')
    print('Identical 300 dpi page pixels. This does not establish template or print acceptance.')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('part',type=Path)
    parser.add_argument('drawing',type=Path)
    args=parser.parse_args()
    compare(args.part,args.drawing)
