"""Bind installed trials to a candidate and recheck their archived CAD output."""
import argparse
from datetime import datetime
from hashlib import sha256
import json
from pathlib import Path
import re
import subprocess
import tempfile
from zipfile import ZipFile

from check_drawing import require
from check_engineer import verify_product, verify_restart
from check_holes import check as holes, check_a4, check_sheet
from check_slots import verify as slots, check_variant
from offline_host import host_alias
from repeat_steps import case_path

DRAW=('engmenu','engclose','engholes','engslots')
RESTART=('engsave','engload')
SOURCE='demo-复核/demo-复核.pdf'


def digest(path):
    return sha256(path.read_bytes()).hexdigest().upper()


def candidate(stage):
    dll=stage/'SWPlateAssistant.dll'
    archive=stage/'SWPlateAssistant-candidate.zip'
    with ZipFile(archive) as z:
        require(sorted(z.namelist())==sorted([dll.name,'templates.json','Setup.ps1','README.md']),'archive contents')
        for p in (dll,stage/'templates.json'):
            require(z.read(p.name)==p.read_bytes(),'package payload')
        require(z.testzip() is None,'archive CRC')
    return digest(dll),digest(archive)


def timeline(rows):
    ids=set()
    fixtures=set()
    end=None
    require(len(rows)>0 and len(rows)%6==0,'incomplete installation cycle')
    for i,row in enumerate(rows):
        mode=(DRAW+RESTART)[i%6]
        require(row['mode']==mode and row['runId'] not in ids and
                re.fullmatch('[0-9a-f]{32}',row['runId']),'run order or identity')
        ids.add(row['runId'])
        require(row['probeHash']==rows[0]['probeHash'] and re.fullmatch('[0-9A-F]{64}',row['probeHash'])
                and row['engineerHash']==rows[0]['engineerHash'],'changed binary')
        if mode not in ('engmenu','engsave'):
            fixture=row['trial']['fixtureId']
            require(re.fullmatch('[0-9a-f]{32}',fixture) and fixture not in fixtures,'reused fixture')
            fixtures.add(fixture)
        start,finish=[datetime.fromisoformat(row[k]) for k in ('startedAt','finishedAt')]
        require(start.tzinfo and finish.tzinfo and finish>start and
                (end is None or start>=end),'overlapping or invalid sessions')
        end=finish


def compare_source(fixture,name,path):
    require(host_alias()=='win10' and re.fullmatch('[0-9a-f]{32}',fixture)
            and name in (SOURCE,'wider.pdf','thicker.pdf'),'fixture source')
    with tempfile.TemporaryDirectory() as tmp:
        original=Path(tmp)/'original.pdf'
        subprocess.run(['scp','-q','-o','BatchMode=yes','-o','ConnectTimeout=8',
                        f'win10:AppData/Local/SWOffline/fixtures/{fixture}/{name}',str(original)],check=True)
        require(digest(original)==digest(path),'different PDF from this fixture')


def group(folder,modes,product,live=False):
    rows=[]
    files={}
    require({d.name for d in folder.iterdir() if d.is_dir()}==set(modes),'group entries')
    for mode in modes:
        case=folder/mode
        identifier,raw=case_path(case,folder.parent.parent,mode)
        payload=(case/'result.json').read_bytes()
        require(raw.read_bytes()==payload and not (case/'failed-output.log').exists(),'controller output')
        row=json.loads(payload)
        require(identifier==row['runId'],'run mismatch')
        verify_product(row,mode,product)
        rows.append(row)
        variants=[]
        if mode in ('engclose','engslots'):
            fixture=slots(row,mode)
            variants=[(mode+'.pdf',SOURCE,10),(mode+'-12.pdf','wider.pdf',12)]
        elif mode in ('engholes','engload'):
            fixture=holes(row,mode,installed_hash=product)
            variants=[(mode+'.pdf',SOURCE,None)]
        require(sorted(f.name for f in case.glob('*.pdf') if not f.name.endswith('-review.pdf'))==
                sorted(v[0] for v in variants),'wrong delivery set')
        for filename,source,width in variants:
            path=case/filename
            if live:
                compare_source(fixture,source,path)
            if width:
                check_variant(path,mode,width)
            elif mode=='engload':
                check_a4(path)
            else:
                check_sheet(path,existing=True)
            files[filename]=digest(path)
    if modes==RESTART:
        verify_restart(*rows,product)
        require((folder/'archive.log').read_text().strip()=='PASS archived test-created profile','profile cleanup')
    return rows,files


def audit(draw,restart,live=False):
    require(draw.parent==restart.parent and draw!=restart,'candidate paths')
    product,archive=candidate(draw.parent)
    rows,files=group(draw,DRAW,product,live)
    tail,more=group(restart,RESTART,product,live)
    rows.extend(tail)
    timeline(rows)
    files.update(more)
    return rows,dict(package=archive,product=product,probe=rows[0]['probeHash'],
                     runs=[r['runId'] for r in rows],pdfs=files)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('draw',type=Path)
    parser.add_argument('restart',type=Path)
    parser.add_argument('--compare-win10',action='store_true',help='also compare bytes with this run’s Win10 fixtures')
    args=parser.parse_args()
    _,record=audit(args.draw,args.restart,args.compare_win10)
    print(json.dumps(record,indent=2))
