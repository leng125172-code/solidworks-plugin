"""A persisted model change must refresh both fields without rewriting the delivered pair."""
import hashlib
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


def verify_installed(first,second,digest):
    from check_engineer import verify_product
    verify_product(first,'engtitlesave',digest)
    verify_product(second,'engtitleload',digest)
    check_restart(first,second,titles=True,installed=True)
    return first['profileId']


def verify_editor(first,raw):
    pids=first.get('editorProcesses')
    require(isinstance(pids,list) and len(pids)==2 and
            all(type(pid) is int and pid>0 for pid in pids) and pids[0]!=pids[1],
            'separate editor processes')
    require(first['trial'].get('titleOrigin')=='installed-editor' and
            first.get('editorHash')==first['profileHash']==hashlib.sha256(raw).hexdigest().upper(),
            'editor provenance')
    data=json.loads(raw)
    profiles=data['profiles']
    require(data['default']=='Title-Test' and [p['name'] for p in profiles]==['GB-A3','GB-A4','Title-Test'],
            'title copy and default')
    require(profiles[0]['fields']==profiles[1]['fields']==[] and
            profiles[2]==dict(profiles[0],name='Title-Test',fields=[
                dict(target='图样名称',property='PlateName',cell=dict(x=361,y=29,width=48,height=18)),
                dict(target='图样代号',property='PlateCode',cell=dict(x=361,y=19.5,width=48,height=8))]),
            'exact title mappings')


def compare_views(initial,updated):
    """10 pixels/mm on GB A3. Exclude only the 180 x 56 mm title block."""
    def render(pdf):
        raw=subprocess.check_output(['pdftoppm','-singlefile','-gray','-r','254',str(pdf)])
        magic,size,depth,image=raw.split(b'\n',3)
        width,height=map(int,size.split())
        require(magic==b'P5' and depth==b'255' and width in (4200,4201) and
                height in (2970,2971) and len(image)==width*height,'A3 raster')
        return width,height,image
    width,height,a=render(initial)
    w,h,b=render(updated)
    require((width,height)==(w,h),'same page size')
    def rows(image,x,y,right,bottom):
        return b''.join(image[i*width+x:i*width+right] for i in range(y,bottom))
    for box in [(0,0,width,2310),(0,2310,2300,2870),(4100,2310,width,2870),(0,2870,width,height)]:
        require(rows(a,*box)==rows(b,*box),'drawing changed outside title block')
    for box in [(3610,2500,4090,2680),(3610,2695,4090,2775)]:
        require(rows(a,*box)!=rows(b,*box),'unchanged title cell')


if __name__=='__main__':
    root=Path(__file__).resolve().parents[1]/'reports'
    import argparse
    parser=argparse.ArgumentParser()
    parser.add_argument('--installed',type=Path,help='archived acceptance directory inside candidate stage')
    stage=parser.parse_args().installed
    if stage:
        out=stage
        require(host_alias()=='win10','Win10 only')
        digest=hashlib.sha256((out.parent/'SWPlateAssistant.dll').read_bytes()).hexdigest().upper()
        first,second=(json.loads((out/mode/'result.json').read_bytes())
                      for mode in ('engtitlesave','engtitleload'))
        fixture=verify_installed(first,second,digest)
        out=out/'title-restart'/fixture
    else:
        fixture=verify(*(json.loads((root/f'{mode}.log').read_text(encoding='utf-8-sig'))
                         for mode in ('titlesave','titleload')))
        out=root/'title-restart'/fixture
    out.mkdir(parents=True,exist_ok=True)
    with tempfile.TemporaryDirectory(dir=out) as tmp:
        if stage:
            for name,source in [('editor', '.editor/profiles.json'),('save','/installed-titlesave.json'),
                                ('load','/installed-titleload.json')]:
                path=Path(tmp)/(name+'.json')
                remote=f'win10:AppData/Local/SWOffline/fixtures/{fixture}{source}'
                subprocess.run(['scp','-q','-o','BatchMode=yes',remote,path],check=True)
                verify_editor(first,path.read_bytes())
        for name,source in [('original','demo-复核/demo-复核.pdf'),('updated','updated.pdf')]:
            path=Path(tmp)/(name+'.pdf')
            remote=f'{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}/{source}'
            subprocess.run(['scp','-q','-o','BatchMode=yes',remote,path],check=True)
            check_sheet(path,updated=name=='updated')
        compare_views(Path(tmp)/'original.pdf',Path(tmp)/'updated.pdf')
        for path in Path(tmp).iterdir():
            path.replace(out/path.name)
    print('PASS: saved part update, linked titles, original PDF and new diagnostic PDF',out)
