"""Build a self-contained, initially blank worksheet from an audited candidate."""
import argparse
import base64
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
from audit_installed import audit, digest
from check_drawing import require
from check_installed_panel import audit as audit_panel
from check_installed_step import audit as audit_step
from hole_preview import preview

CASES = [
    ('engholes', '普通孔板', '已有工程图 · A3 · 2∶1', [
        '核对总宽 80、总高 50、板厚 8。X、Y 两组共用 0、20、25、30、35、40、45，Y 另有 50。',
        '核对 Ø5 贯穿孔在 (20, 45)。6 × Ø3 贯穿孔从 (20, 20) 至 (45, 45)，两轴步距均为 5。',
        '孔注分别指向对应轮廓，侧视可见七孔隐藏线。轴测图无尺寸、未压标题栏。']),
    ('engclose', '密集三槽', '已有工程图 · A3 · 2∶1', [
        '槽中心 X 为 27、55、70，端圆心 Y 为 15、35。左侧 2 × Ø6 孔共用 X=15 和上述两行。',
        '切换改宽前后，两侧槽宽保持 10 和 8，中槽由 10 改为 12，三处均有贯穿说明。',
        '放大主视，核对中槽与右槽的外侧箭头已错层，槽宽文字没有压住总宽 80 的尺寸线。']),
    ('engslots', '横竖双槽', '从零件新建 · A3 · 2∶1', [
        '横槽端圆心为 (15, 15)、(27, 15)。竖槽端圆心为 (40, 15)、(40, 35)。',
        '核对 2 × Ø6 贯穿孔在 (15, 35)、(27, 35)，共用坐标没有重复标注。',
        '切换改宽前后，横槽保持 10，竖槽由 10 改为 12，左侧孔注引线与横槽尺寸箭头分开。']),
    ('engload', 'A4 模板重启', '从零件新建 · A4 · 1∶1', [
        '整图为 A4 竖版，标题栏比例 1∶1，板厚 8。与 A3 孔板对照尺寸数值及孔数。',
        '检查右侧坐标、底部坐标和孔注均可读，轴测图不侵入标题栏。',
        '按实际大小打印原始单页，检查数字、直径符号、中文和隐藏线。未试印时保留待核。'])
]
OPERATIONS = [
    '长测结束且桌面空闲后，启用 SWPlateAssistant，核对模板配置、复核当前图纸、零件出图菜单。只用测试副本。',
    '在模板配置中复制一套模板，核对图框、纸幅、比例、字高及标题栏映射。保存并重启后核对默认项。',
    '在已保存的安装板工程图上记录已有标注和视图，确认左下基准后预览，再次运行命令，删除临时副本。原件保持不变。',
    '从已保存的安装板零件新建，确认标准正面、基准和孔型。选择“标尺寸和孔注”，核对图框、视图、孔注及厚度。',
    '检查独立的正反沉孔与圆角开窗样件。核对背面外圆虚线、方向、孔深、窗口轮廓、圆角数量和半径。此项不能凭本页孔板替代。',
    '在预览副本中制造文字遮挡。用“复核当前图纸 → 定位标注”找到冲突，继续调整后复查。未消除时不能直接交付。',
    '再次运行出图命令，人工核对后保留 SW 工程图与 PDF，点“另存所选文件”。检查独立 SLDDRW 和 PDF，重开并重做时不重复标注、不覆盖同名输出。',
    '仅在测试副本修改模型，核对尺寸关联和过期孔注。关闭文档并退出，确认没有错误报告或残留进程。'
]


def encode(file):
    return base64.b64encode(file.read_bytes()).decode('ascii')


PANEL_CHECKS=[
    '左侧两个正面沉孔外圆为实线，右侧两个背面沉孔外圆为虚线并有反面说明。两组均为 Ø6 贯穿、沉孔 Ø10 深 3。',
    '普通 Ø6 贯穿孔在 (15, 25)。沉孔中心为 X=15、65 与 Y=15、35 的四个组合。核对两组引线。',
    '切换 R4 和 R5，四角同步变化。窗口两边 X 由 26、54 变为 25、55，Y 由 9、41 变为 8、42，板厚仍为 8。'
]
PANELS=[
    ('engpanel','组合板补标','已有工程图 · A3 · 2∶1',PANEL_CHECKS+[
        '侧视保留原图的隐藏线关闭设置。核对轴测图轮廓完整，已有视图未被移动。']),
    ('engpartpanel','组合板新建','从零件新建 · A3 · 2∶1',PANEL_CHECKS+[
        '侧视应有两侧沉孔台肩和窗口虚线。两侧台肩之间留有间隔，轴测图完整且不遮挡标题栏。'])
]


STEP_CHECKS=[
    '上排 Y=38。X=13、30 为两处正面 Ø8 深 3，X=50 为反面 Ø8 深 3，X=67 为正面 Ø8 深 4。底孔均为 Ø4 贯穿。',
    '下排 Y=12。X=13 为 Ø4 贯穿、正面 Ø10 深 3，X=30 为 Ø4 贯穿，X=50 为 Ø4 平底盲孔深 3。七孔共六组孔注。',
    '放大反面沉孔，核对外圆虚线、内圆实线与反面说明。其余四个沉孔外圆为实线。',
    '选中侧视后切换 8 和 12 mm，核对厚度及台肩虚线。主视孔位、孔深和总宽 80 保持不变。',
    '试印 8 mm 原始 A3 单页。实际大小下总宽 80 的两条外轮廓线间距应为 160 mm。记录实测值，核对孔注与虚线。',
    '试印 12 mm 原始 A3 单页。侧视板厚轮廓间距应为 24 mm。记录实测值，检查孔深、引线和图框是否完整。'
]
STEP_LABELS=['整图','主视','侧视','轴测','上排孔注','下排孔注','反面沉孔']


def render_variant(src,tmp,name,expected,count,**extra):
    local=tmp/src.name
    shutil.copyfile(src,local)
    require(digest(local)==expected,'source changed after audit')
    pdf=preview(local)
    dest=tmp/name
    subprocess.run(['pdftoppm','-png','-scale-to','2400',str(pdf),str(dest)],check=True)
    pages=sorted(tmp.glob(dest.name+'-*.png'))
    require(len(pages)==count,'unexpected view set')
    return dict(name=name,pdf=encode(local),pages=[encode(p) for p in pages],**extra)


def add_step(data,stage,folder,tmp):
    case=folder/'engstepped'
    row,hashes=audit_step(stage,case)
    require(row['runId'] not in data['runs'],'repeated step evidence')
    variants=[]
    for n,name in [(8,'engstepped.pdf'),(12,'engstepped-12mm.pdf')]:
        variants.append(render_variant(case/name,tmp,name,hashes[name],7,
                                       label=f'板厚 {n} mm',thickness=n))
    data['runs'].append(row['runId'])
    data['cases'].append(dict(id='engstepped',title='七孔板改厚',entry='已有工程图 · A3 · 2∶1',
                              checks=STEP_CHECKS,labels=STEP_LABELS,variants=variants))


def add_panels(data,stage,folder,tmp):
    seen=set()
    for mode,title,entry,checks in PANELS:
        case=folder/mode
        row,hashes=audit_panel(mode,stage,case)
        fixture=row['trial']['fixtureId']
        require(fixture not in seen and row['runId'] not in data['runs'],'repeated panel evidence')
        seen.add(fixture)
        data['runs'].append(row['runId'])
        variants=[]
        for r in (4,5):
            name=f'window-R{r}.pdf'
            variants.append(render_variant(case/name,tmp,f'{mode}-R{r}.pdf',hashes[name],4,label=f'圆角 R{r}'))
        data['cases'].append(dict(id=mode,title=title,entry=entry,checks=checks,variants=variants))


def build(draw,restart,target,panels=None,step=None):
    _,record=audit(draw,restart)
    if panels is not None:
        require(panels.resolve().parent==draw.resolve().parent,'different candidate directory')
    data=dict(archive=record['package'],runs=record['runs'],cases=[],operations=OPERATIONS)
    with tempfile.TemporaryDirectory() as tmp:
        for mode,title,entry,checks in CASES:
            info=dict(id=mode,title=title,entry=entry,checks=checks,variants=[])
            for suffix in (['','-12'] if mode in ('engclose','engslots') else ['']):
                name=mode+suffix+'.pdf'
                src=(restart if mode=='engload' else draw)/mode/name
                count=7 if mode in ('engload','engholes') else 4
                info['variants'].append(render_variant(src,Path(tmp),name,record['pdfs'][name],count))
            data['cases'].append(info)
        if panels is not None:
            add_panels(data,draw.parent,panels,Path(tmp))
        if step is not None:
            require(step.resolve().parent==draw.resolve().parent,'different step candidate')
            add_step(data,draw.parent,step,Path(tmp))
    html=Path(__file__).with_name('review.html').read_text()
    require(html.count('/*DATA*/')==1,'template placeholder')
    with target.open('x',encoding='utf-8') as out:
        out.write(html.replace('/*DATA*/',json.dumps(data,ensure_ascii=False).replace('<',r'\u003c')))
    print(target)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    for name in ('draw','restart','target'):
        parser.add_argument(name,type=Path)
    parser.add_argument("--panels",type=Path,help="Installed engpanel and engpartpanel acceptance folder")
    parser.add_argument('--step',type=Path,help='Installed engstepped acceptance folder')
    args=parser.parse_args()
    build(args.draw,args.restart,args.target,args.panels,args.step)
