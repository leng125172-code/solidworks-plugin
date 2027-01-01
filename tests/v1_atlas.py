"""Build the printable V1 test atlas from the same rows as the acceptance gates."""
from pathlib import Path
from hashlib import sha256
from io import BytesIO
from tempfile import TemporaryDirectory
import subprocess
import sys
import v1_matrix as matrix

ROOT=matrix.ROOT
DOC=matrix.DOC
ATLAS=DOC/'V1Atlas.pdf'
TITLES=dict(H='十二孔安装板',G='九类独立槽',B='槽窗综合板',P='边缘、通道与实体轮廓',
            X='扩展结构',N='原生出图样件',Q='专项回归',V='交付与跨项检查')
REFS=[('PrintReference',4,'十二孔板总图 R2'),('holes-A3',0,'孔型剖面'),
      ('slots-A3',0,'九类独立槽'),('slots-A3',1,'槽窗综合板'),
      ('slots-A3',2,'槽口与余厚剖面'),('slots-A3',3,'扩展样件 P01–P12')]
A4=[('holes-A4',0,'A4 孔型 01–06'),('holes-A4',1,'A4 孔型 07–12')]
def source(name):
    return DOC/'PrintReference.pdf' if name=='PrintReference' else ROOT/'examples'/(name+'.pdf')

def plan():
    rows=matrix.load()
    matrix.check(rows)
    pages=[]
    for key,title in TITLES.items():
        group=[r for r in rows if r['ID'].startswith(key)]
        count=(len(group)+7)//8
        for i in range(count):
            pages.append((title,group[i*len(group)//count:(i+1)*len(group)//count]))
    if sum(len(g) for _,g in pages)!=len(rows):raise ValueError('Unmapped scope')
    return pages

def build(dest):
    from reportlab.pdfgen import canvas
    from reportlab.pdfbase import pdfmetrics
    from reportlab.pdfbase.ttfonts import TTFont
    from reportlab.lib.colors import HexColor
    from reportlab.lib.pagesizes import A3,landscape
    from pypdf import PdfReader,PdfWriter
    from pypdf.annotations import Link
    pages=plan()
    for key,path in [('cn','droid/DroidSansFallbackFull'),('en','dejavu/DejaVuSans')]:
        pdfmetrics.registerFont(TTFont(key,'/usr/share/fonts/truetype/'+path+'.ttf'))
    w,h=landscape(A3)
    out=PdfWriter()
    ink='#132D42'; teal='#006865'; gray='#466074'; rust='#9F4225'
    def rect(x,y,l,d,color):
        c.setFillColor(HexColor(color));c.rect(x,h-y-d,l,d,stroke=0,fill=1)
    def put(x,y,s,size=14,color=ink,width=1095,lines=1):
        start=x
        # Keep signs and digits together across wrapped dimension lines.
        for index,char in enumerate(s):
            if char in '−0123456789' and (not index or s[index-1] not in '−0123456789.'):
                import re
                number=re.match(r'−?[0-9]+(?:[.][0-9]+)?',s[index:])
                if number and x+pdfmetrics.stringWidth(number.group(),'en',size)>start+width:
                    x=start;y+=size*1.38;lines-=1
                    if lines<1:raise ValueError('overflow '+s)
            f='en' if ord(char)<256 or char in '→∶–≤≥°□−' else 'cn'
            length=pdfmetrics.stringWidth(char,f,size)
            if x+length>start+width:
                x=start;y+=size*1.38;lines-=1
                if lines<1:raise ValueError('overflow '+s)
            c.setFillColor(HexColor(color));c.setFont(f,size);c.drawString(x,h-y,char)
            x+=length
    def begin(title,tag):
        nonlocal c,buf
        buf=BytesIO();c=canvas.Canvas(buf,pagesize=(w,h),invariant=1)
        rect(0,0,w,8,teal)
        put(44,47,'SW   /   V1     +     SOLIDWORKS 2021 SP5.1',13,teal)
        put(880,47,tag,14,teal)
        put(44,99,title,32)
        rect(44,783,1100,1,teal)
        put(44,811,'自建验收样件    /    单位 mm    /    不用于生产加工    /    以原生模型和设计依据核定尺寸',13,gray)
        put(1080,811,'%02d'% (len(out.pages)+1),14,teal)
    def end(title):
        c.showPage();c.save()
        out.add_page(PdfReader(buf).pages[0]);out.add_outline_item(title,len(out.pages)-1)
    def append(refs):
        for name,num,title in refs:
            out.add_page(PdfReader(source(name)).pages[num])
            out.add_outline_item(title,len(out.pages)-1)
    buf=c=None
    record=9+len(pages)
    begin('自动出图与智能标注   /   验收图册','工程师复核版     ·     01')
    put(46,146,f'{sum(len(group) for _,group in pages)} 项检查     /     两个原生入口     /     A3 主册与 A4 试印附页',18,teal)
    rect(45,179,1100,56,'#E8F4F2')
    put(62,214,'先按图号核对模型，再分别从已有工程图补标和零件新建。每个入口独立记录运行编号、原生关联和实印结果。',16)
    for i,(num,title,desc) in enumerate([
        ('02','执行方法','双入口、异常拦截、改模重开、PDF 与打印'),
        ('03 – 04','十二孔安装板','H01–H13    正反面、台肩、锥孔、螺纹及配合'),
        ('05 – 07','槽类与综合板','G01–G09、B01–B11    槽口截面、倒扣和余厚'),
        ('08','边缘、通道与实体轮廓','P01–P12    倒角、圆角、深孔、交叉孔、台阶、凸台、腔、筋与薄壁'),
        (f'09 – {record-1}','逐项验收清单','全量矩阵    含没有对应图例的扩展项、专项回归和交付检查'),
        (str(record),'单项复核记录','每个图号、入口及构建分别留存一页'),
        (f'{record+1} – {record+2}','A4 试印附页','孔型 01–12    按原纸幅、实际大小打印')]):
        y=286+i*61
        put(52,y,num,17,teal);put(196,y,title,18);put(518,y,desc,15,gray)
        rect(45,y+18,1100,1,'#DCE6EA')
    put(45,744,'图例为合成参考。对应编号见清单，图例页内序号按各自分册计。未开发、部分通过和失败均须继续验证。',15,rust)
    end('目录')
    begin('每项如何验证','执行方法     /     A3 横向')
    for i,(title,detail) in enumerate([
        ('锁定样件与设计依据','按图号记录样件版本、配置、加工面和基准。螺纹、配合及用途须有设计记录。缺失、冲突或歧义时，定位并拦截交付。'),
        ('A   已有 SLDDRW 补标','打开测试副本，从安装板助手菜单确认基准。保留原有视图、尺寸和手工位置，核对去重。缺必要视图时先提示，经确认补足后再试。'),
        ('B   从 SLDPRT 新建','另起会话，选模板、纸幅和比例。核对主视、侧视、轴测隐藏线及必要的俯视、背视、剖面和局部放大。'),
        ('检查原生标注','按图中编号逐个核对坐标、直径、圆角、深度、余厚、数量和加工面。背面沉孔外圆应为虚线。相同直径不能替代设计语义。'),
        ('验证重开关联','保留默认的工程图和 PDF，点“另存所选文件”。修改隔离模型副本、保存并重开图纸，复查数值、引用、孔组和避让。重复执行不增标。'),
        ('反例与退出','缺项、冲突、重名、排版无解分别试验。未确认时禁止输出。异常立即停测，保留运行编号和失败证据，检查退出码、事件及残留进程。'),
        ('复核和签字','检查原生图与导出 PDF，按实际纸幅 100% 试印。记录线型、字高、压线、遮挡和留白。按样件保存工程师签核与研发云结果。')]):
        y=155+87*i
        put(45,y,f'{i+1:02}',17,teal);put(101,y,title,18)
        put(101,y+29,detail,15,gray,1035,2)
    put(45,757,'专项反例先检查拦截，再用修复后的正例验证交付。每项均需绑定构建、安装包、DLL 和证据摘要。',15,rust)
    end('执行方法')
    append(REFS)
    for title,group in pages:
        key=group[0]['ID'][0]
        link={'H':'03 / 04','G':'05','P':'08','B':'06 / 07'}.get(key,'按清单另备样件')
        begin(title+'    '+group[0]['ID']+' – '+group[-1]['ID'],'图例页    '+link)
        rect(44,123,1100,39,ink)
        for x,s in zip([55,131,363,811,956,1052],['编号','类型 / 样件','预期结果','视图 / 依据','补标 / 新建','状态']):
            put(x,149,s,14,'#FFFFFF')
        for j,r in enumerate(group):
            y=162+j*74
            if j%2==0:rect(44,y,1100,74,'#EFF5F6')
            put(55,y+30,r['ID'],15,teal);put(55,y+54,r['里程碑'],12,gray)
            put(131,y+23,r['类型'],14,ink,219,2);put(131,y+62,r['样件编号'],12,teal)
            put(363,y+22,r['预期'],13.5,ink,433,3)
            put(811,y+22,r['视图要求'],13,teal,134,1);put(811,y+43,r['设计依据'],12,gray,134,2)
            put(956,y+35,r['SLDDRW']+' / '+r['SLDPRT'],12,gray,91,2)
            put(1052,y+35,r['状态'],13,rust if r['状态']=='失败' else ink,87,2)
        end(group[0]['ID']+'   '+title)
    begin('单项复核记录','每个入口单独填写')
    for j,label in enumerate(['图号与样件版本     /     配置                                         入口     □ 已有图补标       □ 零件新建',
        '运行编号与日期                                                       工程师与复核人',
        '构建 commit     /     安装包、DLL 与证据 SHA-256 索引',
        '基准、加工面与设计依据',
        '预期尺寸、深度、余厚、数量与实际结果',
        '视图、隐藏线、原生关联、改模重开与重复执行',
        '歧义拦截、取消、原件保护与退出状态',
        'PDF 及实印     /     纸幅、比例、设备、字高与遮挡',
        '结论     □ 通过      □ 失败      □ 待复核                          问题编号与复测记录']):
        put(46,147+j*70,label,15,teal);rect(45,191+j*70,1100,1,'#94AEB7')
    end('单项复核记录')
    append(A4)
    for i,num in enumerate([2,3,5,8,9,record,record+1]):
        y=h-286-i*61
        out.add_annotation(0,Link(rect=(44,y-15,1144,y+33),target_page_index=num-1))
    for n,(_,group) in enumerate(pages,9):
        ref={'H':3,'G':5,'P':8,'B':6}.get(group[0]['ID'][0])
        if ref:out.add_annotation(n-1,Link(rect=(866,h-63,1140,h-20),target_page_index=ref-1))
    out.add_metadata({'/Title':'SOLIDWORKS 2021 SP5.1 | V1 自动出图验收图册'})
    out.write(dest)

def verify(path):
    pages=plan()
    raw=subprocess.check_output(['pdftotext','-raw',str(path),'-']).decode().split('\f')
    if len(raw)!=len(pages)+12 or raw[-1].strip():raise ValueError('page count')
    for i,(_,rows) in enumerate(pages,9):
        text=''.join(raw[i-1].split())
        for row in rows:
            signature=''.join(row[k] if k!='SLDPRT' else '/'+row[k] for k in
                              ['ID','里程碑','类型','样件编号','预期','视图要求','设计依据','SLDDRW','SLDPRT','状态'])
            if text.count(''.join(signature.split()))!=1:
                raise ValueError(f"page {i} / {row['ID']} differs from matrix")
    print(f'PASS {len(raw)-1} pages, {sum(len(rows) for _,rows in pages)} checks')

def fingerprint(path):
    return sha256(path.read_bytes()).hexdigest()

def pixels(path,page):
    return subprocess.check_output(['pdftoppm','-singlefile','-scale-to','1100','-f',str(page),'-l',str(page),str(path)])

def check():
    lock=DOC/'V1Atlas.sha256'
    files=[ATLAS,DOC/'V1Matrix.csv',DOC/'PrintReference.pdf',ROOT/'examples'/'H13.properties']+[ROOT/'examples'/s for s in (
        'holes.py','plate_sheet.py','hole_plate.py','sections.csv','grooves.py',
        'slot_plate.py','slot_sheet.py','slot-walls.csv','slot-fragments.csv','slot-sections.csv',
        'channel_probe.py','channel-profiles.csv','channel-sections.csv')]
    write=sys.argv[1:]==['--write']
    if write:
        with TemporaryDirectory(dir=DOC) as tmp:
            pdf=Path(tmp)/ATLAS.name
            build(pdf)
            verify(pdf)
            for i,(name,num,_) in enumerate(REFS+A4):
                target=i+3 if i<6 else 10+len(plan())+i-6
                if pixels(pdf,target)!=pixels(source(name),num+1):
                    raise ValueError(f'render changed on page {target}')
            pdf.replace(ATLAS)
    listing=''.join(f'{fingerprint(p)}  {p.relative_to(ROOT)}\n' for p in files)
    if write:lock.write_text(listing)
    elif listing!=lock.read_text():raise ValueError('reference or matrix changed, rebuild and review atlas')
    else:
        verify(ATLAS)
        if pixels(ATLAS,3)!=pixels(DOC/'PrintReference.pdf',5):
            raise ValueError('H13 overview differs from print reference page 5')

def cases(modes):
    index={row['类型'].split('·')[-1]:(n,row) for n,(_,group) in enumerate(plan(),9)
           for row in group if row['ID'].startswith('N')}
    layered=[f'B{i:02}' for i in range(1,11)]
    extras={'engh07part':['H07'],'engh07drawing':['H07'],'engh13part':['H13'],'engh13drawing':['H13'],'engh13change':['H04','H05','H13'],'h13':['H13'],'a4auto':['N01'],'layered':layered,'partlayered':layered,'layeredpair':layered,'partlayeredpair':layered,'draftonly':['V18','V19'],'mixed':['V18'],
            'teeslot':['G02'],'partteeslot':['G02'],'dovetail':['G03'],'partdovetail':['G03'],
            'deepchannel':['P05'],'partdeepchannel':['P05'],'crosschannel':['P06'],'partcrosschannel':['P06']}
    extras.update({mode:[code] for mode,code in matrix.SLOT_MODES.items()})
    extras.update({mode:[code] for mode,code in matrix.FINISH_MODES.items()})
    by_id={row['ID']:(n,row) for n,(_,group) in enumerate(plan(),9) for row in group}
    for mode in modes:
        if mode in by_id:
            index[mode]=by_id[mode]
        matches=[index[mode]] if mode in index else [by_id[key] for key in extras.get(mode,[])]
        if not matches:
            print(mode,'仅作专项对照，不能替代图号验收')
        for n,row in matches:
            print(mode,'V1Atlas p.%d'%n,row['ID'],row['类型'],row['预期'])

if __name__=='__main__':
    check()
    if sys.argv[1:2]==['--cases']:cases(sys.argv[2:])
