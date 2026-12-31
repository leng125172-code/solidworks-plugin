"""A3 H13 reference artwork. Millimetres from top left. No CAD acceptance."""
import csv
from hashlib import sha256
from math import pi, radians, hypot
from pathlib import Path

import cairo

ROOT = Path(__file__).resolve().parents[1] / 'examples'
AXIS = (6, 1, 1, 1)
HIDDEN = (1.4, .9)


def _data():
    # The callouts use design revision R1, independently of sheet revision.
    # Refuse stale labels if either independent fixture changes.
    for name, expected in (
        ('H13.properties', '9ca0dc5ccfdf76da6c6fd8a3cc9ddcffebe3934f80a9fbd9a041fca21fe25417'),
        ('sections.csv', '3fecf5713eb29a6ffa9b14ae0f20b9be2e4b2f1185edf48130d07974b547ed9e'),
    ):
        if sha256((ROOT/name).read_text().encode()).hexdigest() != expected:
            raise ValueError(f'Review H13 callouts against updated {name}')
    source = dict(s.split('=', 1) for s in (ROOT / 'H13.properties').read_text().splitlines())
    if source.pop('SWP_Holes') != '7|Plate|R1|12' or len(source) != 12:
        raise ValueError('Expected H13 R1')
    design = [source[f'SWP_Hole_{i}'].split('|') for i in range(1, 13)]
    walls = {}
    with (ROOT / 'sections.csv').open() as file:
        for record in list(csv.reader(file))[1:]:
            x, y, top, bottom, d1, d2 = map(float, record)
            walls.setdefault((x, y), []).append((top, bottom, d1, d2))
    for i, row in enumerate(design):
        x, y = 15 + i % 4 * 30, 75 - i // 4 * 30
        if row[:4] != [f'H{i+1:02}', str(x), str(y), '20'] or (x, y) not in walls:
            raise ValueError('Missing or displaced H13 feature')
    return design, walls


def draw(c):
    design, walls = _data()
    c.save()
    c.set_source_rgb(0, 0, 0)

    def line(*pts, width=.22, dash=()):
        c.set_dash(dash)
        c.set_line_width(width)
        c.move_to(*pts[0])
        for p in pts[1:]:
            c.line_to(*p)
        c.stroke()

    def txt(x, y, label, size=3.9, angle=0, bold=False):
        c.save()
        c.translate(x, y)
        c.rotate(radians(angle))
        c.select_font_face('Noto Sans CJK SC', cairo.FONT_SLANT_NORMAL,
                           cairo.FONT_WEIGHT_BOLD if bold else cairo.FONT_WEIGHT_NORMAL)
        c.set_font_size(size)
        a, b, w, h, *_ = c.text_extents(str(label))
        c.move_to(-a-w/2, -b-h/2)
        c.show_text(str(label))
        c.restore()

    def arrow(x, y, dx, dy, length=2.7):
        k = length / hypot(dx, dy)
        a, b = k*dx, k*dy
        c.move_to(x, y)
        c.line_to(x+a-.16*b, y+b+.16*a)
        c.line_to(x+a+.16*b, y+b-.16*a)
        c.close_path()
        c.fill()

    def circle(x, y, r, hidden=False, thread=False):
        c.set_dash(HIDDEN if hidden else ())
        c.set_line_width(.18 if thread else .26 if hidden else .46)
        c.new_sub_path()
        c.arc(x, y, r, 0, 1.5*pi if thread else 2*pi)
        c.stroke()

    # Sheet coordinates use the top left. The common ordinate origin is the
    # lower left of the stock. No hole numbers or lookup table on this sheet.
    left, top = 110, 80
    right, bottom = left+120, top+90
    line((left,top),(right,top),(right,bottom),(left,bottom),(left,top),width=.48)
    # Landing segments for the twelve individual notes in model-record order.
    shelves = [(69,104,55),(113,151,45),(188,229,45),(241,296,55),
               (34,86,116),(34,86,100),(264,321,102),(264,321,116),
               (34,86,161),(34,86,134),(264,321,132),(264,321,163)]
    for row, (lo, hi, level) in zip(design,shelves):
        name, u, v, _, face, end, dia, length, kind, major, pitch, eff, fit, _, tip, sink, angle, *_ = row
        x,y = left+int(u),bottom-int(v)
        pieces=walls[int(u),int(v)]
        diameters={d for p in pieces for d in p[2:] if d}
        for d in sorted(diameters):
            circle(x,y,d/2,d>pieces[0][2])
        if kind=='thread':
            circle(x,y,float(major)/2,thread=True)
        reach=max(diameters)/2+1.8
        for dx,dy in ((reach,0),(0,reach)):
            line((x-dx,y-dy),(x+dx,y+dy),width=.16,dash=AXIS)
        callout=f'Ø{dia} '
        if kind=='pin':
            callout+=f'{fit} 销孔'
        if kind=='thread':
            callout=f'M{major}×{pitch}–{fit} '
        callout+='贯穿' if end=='through' else '深 '+(eff if kind=='thread' else length)
        sub=''
        if row[20]!='-':
            large,depth_mm=row[20].split('@')
            sub=('反面' if face=='back' else '正面')+f'沉孔 Ø{large} 深 {depth_mm}'
        elif kind=='thread':
            sub='底孔 Ø'+dia+(' 贯穿' if end=='through' else f' 深 {length}  /  {tip}°')
        elif sink!='0':
            sub=f'沉头 Ø{sink} × {angle}°'
        elif name=='H07':
            sub='Ø15 深 4，Ø10 深 10'
        elif name=='H08':
            callout='锥孔 Ø10 / Ø8 贯穿'
            sub='锥度 1:10'
        elif name=='H12':
            callout='Ø8 深 14，钻尖 118°'
            sub='Ø14 深 4，锥肩 90°'
        elif end=='blind':
            sub='平底' if tip=='0' else '钻尖 '+tip+'°'
        # Point to the visible opening, including on the reverse counterbore.
        elbow=hi if x>(lo+hi)/2 else lo
        dx,dy=elbow-x,level-y
        f=pieces[0][2]/2/hypot(dx,dy)
        px,py=x+dx*f,y+dy*f
        line((px,py),(elbow,level),(lo if elbow==hi else hi,level))
        arrow(px,py,dx,dy,3.2)
        txt((lo+hi)/2,level-3.35,callout,4.2)
        if sub:
            txt((lo+hi)/2,level+3.35,sub,4.0)

    for vertical, values in [(False,[0,15,45,75,105,120]),(True,[0,15,45,75,90])]:
        def point(a,b):
            return (right+75+b,bottom-a) if vertical else (left+a,bottom+b)
        line(point(0,20),point(values[-1],20))
        circle(*point(0,20),.8)
        for value in values:
            # The projection line starts beyond the nearest centre mark.
            start=1 if value in (0,values[-1]) else -5
            line(point(value,start-(75 if vertical else 0)),point(value,21.5))
            if value:
                arrow(*point(value,20),0 if vertical else -1,1 if vertical else 0,3.6)
            txt(*point(value,26),str(value),4.2,angle=0 if vertical else -90)

    # Aligned side view, with the same scale as the front and all hidden rims.
    sx=341
    line((sx,top),(sx+20,top),(sx+20,bottom),(sx,bottom),(sx,top),width=.48)
    for x in (sx,sx+20):
        line((x,top-1),(x,top-17))
    line((sx,top-15),(sx+20,top-15))
    arrow(sx,top-15,1,0)
    arrow(sx+20,top-15,-1,0)
    txt(sx+10,top-18.5,'20',4.2)
    seen=set()
    rims={}
    for (_,v),pieces in walls.items():
        y=bottom-v
        for a,b,d1,d2 in pieces:
            for sign in (-1,1):
                seen.add(((sx+a,y+sign*d1/2),(sx+b,y+sign*d2/2)))
            for depth,diameter in ((a,d1),(b,d2)):
                if 0<depth<20 and diameter:
                    key=sx+depth,y
                    rims[key]=max(rims.get(key,0),diameter/2)
    for (x,y),r in rims.items():
        seen.add(((x,y-r),(x,y+r)))
    for p,q in sorted(seen):
        line(p,q,width=.19,dash=HIDDEN)
    c.restore()
