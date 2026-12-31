"""Run native drawing cases by structure. A passing case only covers its fixture."""
import argparse
import fcntl
import json
from pathlib import Path
import re
import shutil
import tempfile

from check_drawing import require
from offline_host import host_alias
from hole_preview import preview
from repeat_steps import ROOT, case_path, capture_failure, run_one

# Each mode belongs to one primary group, including cases with auxiliary holes.
GROUPS = {
    'holes': ('孔板', '锥孔、螺纹、销孔配合和多级阶梯孔', {
        'a4auto': ('未保存个人配置时自动选 A4，放弃、重做、另存与重开', ('a4auto.pdf',)),
        'a4part': ('从零件新建 A4 竖版、坐标间距和标题栏避让', ('a4part.pdf',)),
        'precision': ('三位小数孔位与板厚、字体切换、舍入拦截', ('precision.pdf',)),
        'largepart': ('从 SLDPRT 新建大孔板、自动缩放', ('largepart.pdf',)),
        'frompart': ('从 SLDPRT 新建普通孔板、取消再交付', ('frompart.pdf',)),
        'holes': ('普通通孔、主侧视 2:1、轴测隐藏线、共享坐标和数量变化拦截', ('holes.pdf',)),
        'stepped': ('七孔板、平底盲孔、正反沉孔、改板厚', ('stepped.pdf','stepped-12mm.pdf'))}),
    'slots': ('槽类', '混向三槽、四槽及以上、盲槽、斜槽、T 形槽、燕尾槽及功能槽', {
        'slots': ('单个横向腰形通槽', ('slots.pdf',)),
        'slotmix': ('单个竖向腰形通槽配孔、改槽宽', ('slotmix.pdf','slotmix-12.pdf')),
        'partslots': ('从零件新建横竖双槽板、仅改竖槽宽、验证原件保护', ('partslots.pdf','partslots-12.pdf')),
        'slotguard': ('禁放区阻止槽宽生成、已有重叠定位与无交付', ()),
        'closeslot': ('密集三槽、槽宽尺寸线错层、改宽重开', ('closeslot.pdf','closeslot-12.pdf')),
        'tripleslot': ('平行三槽共用两排孔位，左 10 右 8，仅改中槽宽', ('tripleslot.pdf','tripleslot-12.pdf')),
        'parallelslot': ('左右平行双槽、共用两排孔位、仅改右槽宽', ('parallelslot.pdf','parallelslot-12.pdf')),
        'offsetslot': ('偏置竖槽与横槽配孔、改宽后核对实体与图纸圆心', ('offsetslot.pdf','offsetslot-12.pdf')),
        'dualslot': ('横竖双槽配孔、共用坐标、仅改竖槽宽', ('dualslot.pdf','dualslot-12.pdf'))}),
    'windows': ('开窗', '多窗、不等圆角和盲腔', {
        'partwindow': ('从零件新建通窗配孔、改半径和窗边', ('window-R4.pdf','window-R5.pdf')),
        'window': ('四圆角通窗配普通孔、改半径和窗边', ('window-R4.pdf','window-R5.pdf'))}),
    'combined': ('组合板', '同板孔、槽、窗全部混合', {
        'partpanel': ('从零件新建通窗、普通孔和正反沉孔组合板', ('window-R4.pdf','window-R5.pdf')),
        'panel': ('通窗、普通孔、正反沉孔、文字避让', ('window-R4.pdf','window-R5.pdf'))}),
}


def select(names):
    require(names and len(set(names))==len(names) and all(n in GROUPS for n in names),'invalid group')
    return [(name,mode) for name in names for mode in GROUPS[name][2]]


def table(names,states):
    lines=['# 结构出图测试','','仅列本批次自建样件。通过仅适用于对应行。','',
           '|组别|样件|核对项|本次结果|','|---|---|---|---|']
    for name,mode in select(names):
        title,_,cases=GROUPS[name]
        lines.append(f'|{title}|{mode}|{cases[mode][0]}|{states.get(mode,"未运行")}|')
    lines.extend(['','## 本批未覆盖',''])
    for name in names:
        title,pending,_=GROUPS[name]
        lines.append(f'- {title}还需单独验证{pending}。')
    return '\n'.join(lines)+'\n'


def run(names,root=ROOT,execute=run_one):
    cases=select(names)
    require(host_alias()=='win10','only win10 is enabled')
    reports=root/'reports'
    reports.mkdir(exist_ok=True)
    with (reports/'repeat.lock').open('a') as lock:
        fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
        batch=Path(tempfile.mkdtemp(prefix='structures-',dir=reports))
        print(batch,flush=True)
        states={}
        def update(value):
            states[mode]=value
            tmp=batch/'index.tmp'
            tmp.write_text(table(names,states),encoding='utf-8')
            tmp.replace(batch/'index.md')
        binary=None
        for group,mode in cases:
            folder=batch/group/mode
            folder.mkdir(parents=True)
            update('运行中')
            print(group,mode,flush=True)
            try:
                names_pdf=GROUPS[group][2][mode][1]
                previous={file:(reports/file).stat().st_ino for file in names_pdf if (reports/file).is_file()}
                execute(mode,folder)
                run_id,raw=case_path(folder,reports,mode)
                data=raw.read_bytes()
                require(data==(reports/(mode+'.log')).read_bytes(),'stale log')
                record=json.loads(data.decode('utf-8-sig'))
                require(record['mode']==mode and record['runId']==run_id and
                        record['status']=='passed' and record['phase']=='done','wrong trial')
                binary=binary or record['probeHash']
                require(re.fullmatch('[a-fA-F0-9]{64}',binary) and binary==record['probeHash'],'binary changed')
                (folder/'result.json').write_bytes(data)
                source=reports
                if mode in ('panel','window','partwindow','partpanel'):
                    fixture=record['trial']['fixtureId']
                    require(re.fullmatch('[0-9a-f]{32}',fixture),'fixture')
                    source=reports/mode/fixture
                links=[f'[记录]({group}/{mode}/result.json)']
                for pdf in names_pdf:
                    if source==reports:
                        require(previous.get(pdf)!=(source/pdf).stat().st_ino,'stale PDF')
                    require((source/pdf).read_bytes().startswith(b'%PDF-'),'invalid PDF')
                    shutil.copyfile(source/pdf,folder/pdf)
                    if mode in ('holes','a4auto','a4part','frompart','largepart','precision','closeslot','tripleslot','parallelslot','offsetslot','partslots','partwindow','partpanel') and shutil.which('gs') and shutil.which('pdfunite'):
                        review=preview(folder/pdf)
                        if mode == 'holes':
                            try:
                                from hole_screen import screen, FONT
                            except ModuleNotFoundError as exc:
                                print(f'跳过并排复核页，缺少 {exc.name}')
                            else:
                                if FONT.is_file():
                                    comparison = screen(folder/pdf, review)
                                    links.insert(0, f'[主视、侧视、轴测并排放大]({group}/{mode}/{comparison.name})')
                        caption='主侧视、轴测、孔注和坐标放大' if mode=='holes' else '分视图放大复核'
                        links.append(f'[{caption}]({group}/{mode}/{review.name})')
                    links.append(f'[{pdf}]({group}/{mode}/{pdf})')
                update('通过 '+' '.join(links))
            except BaseException:
                update(f'未通过，已停止 [日志]({group}/{mode}/controller.log)')
                capture_failure(folder,reports,mode)
                raise
        return batch


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('groups',nargs='*',metavar='GROUP',help=', '.join(GROUPS))
    parser.add_argument('--run',action='store_true',help='start the native Win10 tests')
    args=parser.parse_args()
    names=args.groups or list(GROUPS)
    if any(n not in GROUPS for n in names) or len(set(names))!=len(names):
        parser.error('unknown or repeated group')
    if args.run:
        run(names)
    else:
        print(table(names,{}))
