"""Run only on the isolated Win10 fixture immediately after engstepped."""
import argparse
from hashlib import sha256
import json
import re
from pathlib import Path
import subprocess
from zipfile import ZipFile
import fcntl
import tempfile
from audit_installed import candidate
from check_installed_step import audit
from check_drawing import require
from offline_host import host_alias

ROOT=Path(__file__).resolve().parents[1]


def validated(stage):
    dll,archive=candidate(stage)
    defaults=(ROOT/'offline/templates.json').read_bytes()
    require((stage/'templates.json').read_bytes()==defaults,'public defaults')
    expected=(ROOT/'packaging/Setup.ps1').read_text().replace('@DLL_HASH@',dll).replace(
        '@SEED_HASH@',sha256(defaults).hexdigest().upper())
    path=stage/'SWPlateAssistant-candidate.zip'
    with ZipFile(path) as z:
        require(z.read('Setup.ps1')==expected.encode('utf-8-sig'),'unreviewed setup script')
    return path,dll,archive


def check_receipt(lines,now,old):
    preserved='PASS profile and five files preserved'
    require(now!=old and lines==[
        'PASS current Verify','PASS wrong version rejected','PASS current Uninstall',
        'PASS previous Check',preserved,'PASS previous Install','PASS previous Verify',
        preserved,'PASS previous Uninstall','PASS current Check',preserved,
        'PASS current Install','PASS current Verify',preserved,f'PASS restored {now} after {old}'
    ],'rollback incomplete')


def run(current,previous,step):
    require(host_alias()=='win10','isolated Win10 only')
    with (ROOT/'reports/runs/controller.lock').open('a') as lock:
        fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
        now,old=validated(current),validated(previous)
        require(now[1]!=old[1],'same assembly')
        audit(current,step,live=True)
        run_id=json.loads((step/'result.json').read_bytes())['runId']
        out=Path(tempfile.mkdtemp(prefix='rollback-',dir=current))
        require(re.fullmatch(r'rollback-[a-z0-9_]+',out.name) and
                re.fullmatch('[0-9a-f]{32}',run_id),'remote identity')
        remote='AppData/Local/SWOffline/'+out.name
        print(out,flush=True)
        ssh=['ssh','-o','BatchMode=yes','-o','ConnectTimeout=8','win10']
        subprocess.run([*ssh,'mkdir '+remote.replace('/','\\')],check=True)
        for src,name in [(now[0],'current.zip'),(old[0],'previous.zip'),
                         (ROOT/'packaging/TestRollback.ps1','TestRollback.ps1')]:
            subprocess.run(['scp','-q','-o','BatchMode=yes',str(src),'win10:'+remote+'/'+name],check=True)
        cmd=['powershell','-NoProfile','-NonInteractive','-ExecutionPolicy','RemoteSigned',
             '-File',remote+'/TestRollback.ps1','-CurrentHash',now[2],'-PreviousHash',old[2],'-StepRun',run_id]
        log=out/'result.log'
        with log.open('xb') as stream:
            proc=subprocess.run([*ssh,*cmd],stdout=stream,stderr=subprocess.STDOUT)
        lines=log.read_text(errors='replace').splitlines()
        print(*lines,sep='\n')
        proc.check_returncode()
        check_receipt(lines,now[1],old[1])


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    for name in ('current','previous','step'):
        parser.add_argument(name,type=Path)
    run(**vars(parser.parse_args()))
