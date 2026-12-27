"""Screen-only vector comparison for the validated ordinary A3 hole fixture."""
from io import BytesIO
from pathlib import Path
import tempfile

from pypdf import PdfReader, PdfWriter, Transformation
from pypdf.generic import RectangleObject, Fit
from pypdf.annotations import Link
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.pdfgen.canvas import Canvas

FONT = Path('/usr/share/fonts/truetype/droid/DroidSansFallbackFull.ttf')


def screen(source, review):
    from check_holes import check_sheet
    check_sheet(source, existing=True)
    detail = PdfReader(review)
    if len(detail.pages) != 7:
        raise ValueError('Expected seven review pages')
    pdfmetrics.registerFont(TTFont('CJK', str(FONT)))
    stream = BytesIO()
    canvas = Canvas(stream, pagesize=(1500, 850))

    def label(x, y, text, size, color='#143146', font='CJK'):
        canvas.setFillColor(color)
        canvas.setFont(font, size)
        canvas.drawString(x, y, text)

    label(30, 792, '普通通孔板', 36)
    label(254, 795, '孔组与共用坐标', 24, '#287068')
    label(1130, 796, '屏幕放大复核　各视图独立缩放', 22)
    panels = [
        ('01', '主视图', '孔径、数量与共用坐标', 20, 940, (35, 23, 254, 165)),
        ('02', '侧视图', '板厚与孔的隐藏线', 972, 176, (334, 23, 38, 135)),
        ('03', '轴测图', '通孔与背面轮廓', 1160, 320, (325, 159, 56, 67)),
    ]
    for number, title, subtitle, left, width, _ in panels:
        canvas.setFillColor('#e6f2f1')
        canvas.rect(left, 714, width, 51, fill=1, stroke=0)
        label(left+13, 730, number, 23, '#287068', 'Helvetica-Bold')
        label(left+55, 729, title, 24)
        label(left+11, 680, subtitle, 18)
    label(30, 23, '点击上方任一视图放大，或查看局部', 21)
    details = ('孔注', '横向坐标', '纵向坐标')
    for i, name in enumerate(details):
        left = 400 + i*185
        canvas.setFillColor('#14675f')
        canvas.roundRect(left, 9, 170, 45, 6, fill=1, stroke=0)
        label(left+85-len(name)*11, 23, name, 22, '#ffffff')
    label(1160, 23, '打印请用原始单页工程图', 20, '#426075')
    canvas.save()
    writer = PdfWriter()
    page = writer.add_page(PdfReader(stream).pages[0])
    k = 72 / 25.4
    for _, _, _, left, width, (x, y, w, h) in panels:
        view = PdfReader(source).pages[0]
        bottom = 297-y-h
        view.cropbox = RectangleObject([x*k, bottom*k, (x+w)*k, (297-y)*k])
        scale = min((width-8)/w, 608/h)
        dx = left+(width-w*scale)/2
        dy = 360-h*scale/2
        transform = Transformation().translate(-x*k, -bottom*k).scale(scale/k).translate(dx, dy)
        page.merge_transformed_page(view, transform)

    for zoom in detail.pages[1:]:
        writer.add_page(zoom)
    titles = ['三视图总览', *(panel[1] for panel in panels), *details]
    for index, title in enumerate(titles):
        writer.add_outline_item(title, index, fit=Fit.fit())
    areas = [(left, 56, left+width, 765) for _, _, _, left, width, _ in panels]
    areas.extend((400+i*185, 9, 570+i*185, 54) for i in range(len(details)))
    for index, area in enumerate(areas, 1):
        writer.add_annotation(0, Link(rect=area, target_page_index=index, fit=Fit.fit()))
    target = source.with_name(source.stem+'-screen.pdf')
    with tempfile.TemporaryDirectory(dir=source.parent) as temp:
        out = Path(temp)/target.name
        writer.write(str(out))
        out.replace(target)
    return target


if __name__ == '__main__':
    import argparse
    from hole_preview import preview
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source', type=Path)
    source = parser.parse_args().source
    if source.name not in ('holes.pdf','engholes.pdf'):
        parser.error('Only the ordinary holes.pdf or engholes.pdf fixture is supported')
    print(screen(source, preview(source)))
