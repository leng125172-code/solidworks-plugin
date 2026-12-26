"""A persisted model change must refresh both fields without rewriting the delivered pair."""
import json
from pathlib import Path
import subprocess
import tempfile
from check_drawing import require
from check_holes import check, check_restart, check_sheet
from offline_host import host_alias


def verify(first,second):
    check_restart(first,second,titles=True)
    fixture=check(first,'titlesave')
    require(first['trial'].get('persisted')=='testPartOnly','model update')
    for key,value in dict(titleRestart='bothLinked',sheetCount='19',titleFiles='unchanged',loadWarning='0').items():
        require(second['trial'].get(key)==value,key)
    return fixture


if __name__=='__main__':
    root=Path(__file__).resolve().parents[1]/'reports'
    fixture=verify(*(json.loads((root/f'{mode}.log').read_text(encoding='utf-8-sig'))
                     for mode in ('titlesave','titleload')))
    out=root/'title-restart'/fixture
    out.mkdir(parents=True,exist_ok=True)
    with tempfile.TemporaryDirectory(dir=out) as tmp:
        for name,source in [('original','demo-复核/demo-复核.pdf'),('updated','updated.pdf')]:
            path=Path(tmp)/(name+'.pdf')
            remote=f'{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}/{source}'
            subprocess.run(['scp','-q','-o','BatchMode=yes',remote,path],check=True)
            check_sheet(path,updated=name=='updated')
        for path in Path(tmp).glob('*.pdf'):
            path.replace(out/path.name)
    print('PASS: saved part update, linked titles, original PDF and new diagnostic PDF',out)
