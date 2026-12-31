"""Compare the approved R1 ordinary plate with one fresh native PDF, without altering either."""
from hashlib import sha256
import json
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory

import cairo
from check_drawing import require
from check_holes import check, check_a4

ROOT=Path(__file__).resolve().parents[1]
MASTER="d0be0e3472a9492e5d8fd93fd104bad3ed6b3a04d8c0586c7de6dfc378bb10d1"


def render(src, dst):
    subprocess.run(['pdftocairo','-png','-singlefile','-r','160',src,dst],check=True)
    return cairo.ImageSurface.create_from_png(str(dst)+'.png')


def compare(run):
    raw=(run/'output.log').read_bytes()
    report=json.loads(raw)
    pdf=run/'a4auto.pdf'
    fixture=check(report,'a4auto')
    require(json.loads((run/'a4auto.json').read_bytes())==dict(run=report['runId'],fixture=fixture,
        log=sha256(raw).hexdigest(),pdf=sha256(pdf.read_bytes()).hexdigest(),probe=report['probeHash']),'A4 binding')
    require(re.fullmatch('a4auto-[0-9a-f]{32}',run.name) and run.name=='a4auto-'+report['runId'],'run mismatch')
    require(re.fullmatch('[0-9a-fA-F]{64}',report['probeHash']),'probe digest')
    reference=ROOT/'docs/PrintReference.pdf'
    require(sha256(reference.read_bytes()).hexdigest()==MASTER,'master changed')
    check_a4(pdf)
    target=run/'R1-vs-native.pdf'
    with TemporaryDirectory(dir=run) as folder:
        d=Path(folder)
        subprocess.run(['pdfseparate','-f','1','-l','1',reference,d/'page-%d.pdf'],check=True)
        left=d/'page-1.pdf'
        cover=d/'overview.pdf'
        surface=cairo.PDFSurface(str(cover),1190.55,841.89)
        c=cairo.Context(surface)
        c.select_font_face('Noto Sans CJK SC')
        def label(x,y,text,size=14):
            c.set_font_size(size)
            c.move_to(x,y)
            c.show_text(text)
        c.set_source_rgb(.94,.95,.96)
        c.paint()
        c.set_source_rgb(.08,.17,.26)
        label(34,38,'普通孔板   /   A4 自动选纸对照',23)
        label(690,36,'SOLIDWORKS 2021 SP5.1     ·     '+report['probeHash'][:8]+'     ·     '+report['runId'][:8],14)
        for i,(src,title) in enumerate([(left,'01    已确认版式    /    REF-01-R1'),(pdf,'02    零件菜单输出    /    GB-A4')]):
            image=render(src,d/str(i))
            c.save()
            x=40+i*575
            label(x,73,title,16)
            c.translate(x,86)
            c.set_source_rgb(1,1,1)
            c.rectangle(0,0,534,667)
            c.fill()
            scale=653/image.get_height()
            c.translate((534-scale*image.get_width())/2,7)
            c.scale(scale,scale)
            c.set_source_surface(image)
            c.paint()
            c.restore()
        label(40,786,'重点核对    /    孔组引线、共用坐标与 80 总宽的位置、三孔局部放大、轴测虚线和四角模板。',16)
        label(40,816,'本页仅供屏幕对照。第 2 页为参考原图，第 3 页为插件输出。按 A4 实际大小 100% 试印，未签核前禁止投产。')
        surface.finish()
        subprocess.run(['pdfunite',cover,left,pdf,d/'merged.pdf'],check=True)
        (d/'merged.pdf').replace(target)
    return target


if __name__=='__main__':
    import argparse
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('run',type=Path)
    args=parser.parse_args()
    print(compare(args.run))
