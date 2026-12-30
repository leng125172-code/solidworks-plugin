"""A4 visual master pair for the four-corner editor preset. No CAD evidence."""
from pathlib import Path
import math
import cairo
import subprocess
from tempfile import TemporaryDirectory

PDF = Path(__file__).resolve().parents[1]/'docs/CornerProof.pdf'
mm = 72/25.4


def sheet(c, code, name, d, *, frame_only=False, width=210):
    def line(*pts, width=.22, dash=()):
        c.set_line_width(width)
        c.set_dash(dash)
        c.move_to(*pts[0])
        for p in pts[1:]:
            c.line_to(*p)
        c.stroke()
    def rect(x,y,w,h,t=.25):
        line((x,y),(x+w,y),(x+w,y+h),(x,y+h),(x,y),width=t)
    def label(x,y,s,h=3.4,angle=0):
        c.save()
        c.translate(x,y)
        c.rotate(math.radians(angle))
        c.select_font_face('Noto Sans CJK SC')
        c.set_font_size(h)
        a,b,w,k,*_=c.text_extents(str(s))
        c.move_to(-a-w/2,-b-k/2)
        c.show_text(str(s))
        c.restore()
    wide=width-210
    rect(10,10,width-20,277,.48)
    rect(5,5,width-10,287,.3)
    columns=4 if not wide else 8
    pitch=(width-20)/columns
    for i in range(columns):
        label(10+(i+.5)*pitch,7.5,i+1,2.8)
        if i: line((10+i*pitch,5),(10+i*pitch,10))
    for i in range(6):
        label(7.5,10+(i+.5)*277/6,chr(65+i),2.8)
        if i: line((5,10+i*277/6),(10,10+i*277/6))
    rect(10,10,85,14)
    label(52.5,17,code,4.5,180)
    c.save()
    c.translate(wide,0)
    rect(145,10,55,40)
    label(172.5,13,'切削加工允许偏差表',3.8)
    for y in [16,23,27.5,32,36.5,41,45.5]:
        line((145,y),(200,y))
    for x in [164,183]:
        line((x,16),(x,50))
    for x,subtitle in [(154.5,'（大于）'),(173.5,'（到）')]:
        label(x,17.8,'基本尺寸',3)
        label(x,21.2,subtitle,3)
    label(191.5,19.5,'偏差',3.1)
    for i,row in enumerate([('0.2','6','+0.1'),('6','30','+0.2'),
                            ('30','120','+0.3'),('120','400','+0.5'),('400','1000','+0.8'),('1000','2000','+1.2')]):
        for x,v in zip([154.5,173.5,191.5],row):
            label(x,25.25+4.5*i,v,3.1)
    label(121,36,'其余')
    line((127,31),(131,38),(139,24),width=.4)
    line((127,31),(135,31),width=.4)
    label(131,28,'3.2',3.9)
    c.restore()
    c.save()
    if wide: c.translate(111,35)
    for i,s in enumerate(['技术要求','1. 未注倒角 1×45°。','2. 未注尺寸的极限偏差按 GB/T 1804-2000 中的 m 级执行。',
                          '3. 未注尺寸的形位偏差按 GB/T 1184-1996 中的 k 级执行。','4. 6061-T6 表面硬质氧化。']):
        c.select_font_face('Noto Sans CJK SC')
        c.set_font_size(3.6)
        c.move_to(14,202+i*6)
        c.show_text(s)
    c.restore()
    c.save()
    c.translate(wide,0)
    rect(10,231,190,56)
    for x in [87,139]:
        line((x,231),(x,287))
    for y in range(238,287,7):
        line((10,y),(87,y))
    for x in [22,34,60,73]:
        line((x,231),(x,259))
    for x,s in zip([16,28,47,66.5,80],['标记','处数','更改内容','签名','日期']):
        label(x,255.5,s,2.8)
    for x in [24,48,61]:
        line((x,259),(x,287))
    for i,s in enumerate(['设计','校对','审核','工艺']):
        label(17,262.5+i*7,s,3)
    label(54.5,262.5,'标准化',3)
    label(54.5,283.5,'批准',3)
    for y in [248,256,266,276]:
        line((87,y),(139,y))
    label(113,239,'6061-T6 表面硬质氧化',3.3)
    line((107,248),(107,256))
    label(97,252,'ERP 代码',3)
    label(123,252,'DEMO-'+str(d),3)
    for x in [110,124]:
        line((x,256),(x,276))
    for x,s,v in [(98.5,'零件等级','C'),(117,'数量','1'),(131.5,'比例','1:1')]:
        label(x,261,s,3.1)
        label(x,271,v)
    label(113,281.5,'共 1 张     第 1 张')
    for y in [243,258,273]:
        line((139,y),(200,y))
    caption=('A3' if wide else 'A4')+'   /   '+('待复核样张   ·   mm' if frame_only else '模板校样')
    for y,s,h in [(237,caption,3.4),(250,name,4.6),(265,code,4.3),(280,'脱敏示例 · 禁止投产',3.3)]:
        label(169.5,y,s,h)

    c.restore()
    if frame_only: return

    # Main and side at 1:1. The isometric illustration uses the same bore centres.
    rect(39,84,80,50,.5)
    rect(158,84,8,50,.5)
    for y in [94,124]:
        for x in [49,109]:
            c.set_line_width(.45)
            c.set_dash(())
            c.arc(x,y,d/2,0,2*math.pi)
            c.stroke()
            for a,b in [(7,0),(0,7)]:
                line((x-a,y-b),(x+a,y+b),dash=(5,1,2,1))
        for z in [y-d/2,y+d/2]:
            line((158,z),(166,z),dash=(2,1))
    def dim(a,b,axis,k,positions):
        def p(u,v):
            return (v,u) if axis else (u,v)
        for u in positions:
            start = a if u in (positions[0],positions[-1]) else (116 if axis else 131)
            line(p(u,start),p(u,b+2*k))
            sign=-1 if axis else 1
            for v in ([-.55,.55] if u!=positions[-1 if axis else 0] else []):
                line(p(u,b),p(u-sign*2.5,b+v))
            label(*p(u,b+5*k),positions[-1]-u if axis else u-positions[0],3.5,0 if axis else -90)
        line(p(positions[0],b),p(positions[-1],b))
    dim(135,150,0,1,[39,49,109,119])
    dim(120,135,1,1,[84,94,124,134])
    for x in [158,166]:
        line((x,82),(x,66))
    line((158,68),(177,68))
    line((158,68),(161,67.5))
    line((166,68),(163,68.5))
    label(173,64,8,4)
    t=d/2/math.sqrt(2)
    line((49+t,94-t),(79,64),(114,64))
    line((49+t,94-t),(51+t,91-t))
    line((49+t,94-t),(52+t,92-t))
    label(96.5,60,'4 × Ø'+str(d)+' 贯穿',4)
    def iso(x,y,z=0):
        return (157+.39*x+.25*z,151+.16*x+.42*y-.32*z)
    ring=[(0,0),(80,0),(80,50),(0,50),(0,0)]
    line(*(iso(x,y) for x,y in ring),width=.4)
    line(*(iso(x,y,8) for x,y in ring[:3]),width=.4)
    line(*(iso(x,y,8) for x,y in ring[2:]),dash=(1.5,1))
    for x,y in ring[:4]:
        line(iso(x,y),iso(x,y,8),dash=(1.5,1) if (x,y)==(0,50) else ())
    for x in [10,70]:
        for y in [10,40]:
            for z in [8,0]:
                line(*(iso(x+d/2*math.cos(i*math.pi/24),y+d/2*math.sin(i*math.pi/24),z)
                       for i in range(49)),dash=(1,.65) if z else ())
    label(178,192,'轴测示意',3)
    c.show_page()


def build():
    with cairo.PDFSurface(str(PDF),210*mm,297*mm) as surface:
        surface.set_metadata(cairo.PDF_METADATA_CREATE_DATE,'2026-12-28T00:00:00Z')
        c=cairo.Context(surface)
        c.scale(mm,mm)
        sheet(c,'SAMPLE-0001','定位板 A',6)
        sheet(c,'SAMPLE-0002','定位板 B',8)


def check(path):
    with TemporaryDirectory() as tmp:
        prefix=Path(tmp)/'page'
        subprocess.run(['pdftoppm','-r','127','-gray',str(path),str(prefix)],check=True)
        files=sorted(Path(tmp).glob('*.pgm'))
        if len(files)!=2:
            raise ValueError('Expected two specimens')
        pages=[p.read_bytes().split(b'255\n',1)[1] for p in files]
        width,height=map(int,files[0].read_bytes().splitlines()[1].split())
        if width not in (1050,1051) or height not in (1485,1486):
            raise ValueError("Unexpected page size")
        if any(len(p)!=width*height for p in pages):
            raise ValueError('Expected A4 portrait')
        for x,y,w,h,same in [(115,10,85,40,True),(10,195,155,36,True),(10,10,85,14,False),(139,258,61,15,False)]:
            blocks=[b''.join(p[j*width+x*5:j*width+(x+w)*5] for j in range(y*5,(y+h)*5)) for p in pages]
            if (blocks[0]==blocks[1])!=same or min(blocks[0])>64:
                raise ValueError((x,y,'unexpected corner change or empty'))
        for i in [1,2]:
            text=subprocess.check_output(['pdftotext','-f',str(i),'-l',str(i),'-raw',str(path),'-']).decode()
            if text.count('SAMPLE-000'+str(i))!=2 or '3.2' not in text or '技术要求' not in text:
                raise ValueError(text)


if __name__=='__main__':
    build()
    check(PDF)
