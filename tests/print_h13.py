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
    # The sectional callouts below are dimensioned specifically for R1.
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

    def bevel(x, y, ex, ey, label):
        # Sloping leaders terminate on the actual feature edge.
        arrow(x, y, ex-x, ey-y)
        line((x, y), (ex, ey))
        txt(ex, ey + (3 if ey > y else -3), label)

    def depth(x, y, a, b, off, value):
        for z in (a, b):
            line((x, y+z), (x+off+1.5, y+z))
        rail = x + off
        if b - a < 6:
            arrow(rail, y+a, 0, -1)
            arrow(rail, y+b, 0, 1)
            line((rail, y+a-4), (rail, y+b+4))
        else:
            arrow(rail, y+a, 0, 1)
            arrow(rail, y+b, 0, -1)
            line((rail, y+a), (rail, y+b))
        if b == 20:
            line((rail, y+b), (rail, y+b+8))
            txt(rail, y+b+11, value, 3.8)
        else:
            line((rail, y+a), (rail, y+a-8))
            txt(rail, y+a-11, value, 3.8)

    def circle(x, y, r, hidden=False, thread=False):
        c.set_dash(HIDDEN if hidden else ())
        c.set_line_width(.18 if thread else .26 if hidden else .46)
        c.new_sub_path()
        c.arc(x, y, r, 0, 1.5*pi if thread else 2*pi)
        c.stroke()

    def plate(ox, oy, back=False):
        k = .5 if back else 1
        c.rectangle(ox, oy, 120*k, 90*k)
        c.set_dash(())
        c.set_line_width(.46)
        c.stroke()
        for row in design:
            name, u, v = row[:3]
            x = ox+k*(120-int(u) if back else int(u))
            y = oy+k*(90-int(v))
            pieces = walls[int(u), int(v)]
            diameters = {d for p in pieces for d in p[2:] if d}
            blind = back and row[5] == 'blind'
            aperture = pieces[-1][3] if back else pieces[0][2]
            for d in sorted(diameters):
                circle(x, y, k*d/2, blind or d > aperture)
            if row[8] == 'thread':
                circle(x, y, k*float(row[9])/2, blind, True)
            radius = k*max(diameters)/2+1.8
            line((x, y-radius), (x, y+radius), width=.16, dash=AXIS)
            if back:
                line((x-radius, y), (x+radius, y), width=.16, dash=AXIS)
            else:
                txt(x+9, y-10, name, 3.6)

    plate(34, 72)
    for x in (34, 154):
        line((x, 71), (x, 57))
    line((34, 59), (154, 59))
    arrow(34, 59, 1, 0)
    arrow(154, 59, -1, 0)
    txt(94, 56, '120')
    for y in (72, 162):
        line((33, y), (19, y))
    line((21, 72), (21, 162))
    arrow(21, 72, 0, 1)
    arrow(21, 162, 0, -1)
    txt(18.2, 117, '90', angle=-90)
    for y, code in zip((87, 117, 147), 'CBA'):
        line((28, y), (160, y), width=.18, dash=(9, 1, 1, 1))
        for x in (28, 160):
            # X runs right and the front face is at the top of each section.
            # Look from the lower edge of the front view towards increasing Y.
            line((x, y), (x, y+7), width=.4)
            arrow(x, y, 0, 1, 3.6)
            txt(x, y+10, code, 4.1, bold=True)
    circle(34, 162, 1)
    txt(34, 167, 'O')
    arrow(55, 162, -1, 0)
    arrow(34, 141, 0, 1)
    txt(58, 166, 'X')
    txt(38, 138, 'Y')
    txt(94, 166, '主视图  1:1', 3.9, bold=True)

    plate(49, 176, True)
    txt(79, 172, '背视图  1:2', 3.8)
    bevel(104.75, 198.5, 118, 189, 'H05')
    txt(152, 198, '侧视图  1:2', 3.8, angle=-90)
    # Viewed from the right. The print front is the left edge.
    c.rectangle(130, 176, 10, 45)
    c.set_line_width(.46)
    c.set_dash(())
    c.stroke()
    seen = set()
    rims = {}
    for (_, v), pieces in walls.items():
        y = 176+(90-v)/2
        for a, b, d1, d2 in pieces:
            for sign in (-1, 1):
                seen.add(((130+a/2, y+sign*d1/4), (130+b/2, y+sign*d2/4)))
            # Both rims project to the same depth at an abrupt step. Include
            # the larger rim even when the counterbore opens on the rear.
            for depth_mm, diameter in ((a, d1), (b, d2)):
                if 0 < depth_mm < 20 and diameter:
                    key = (130+depth_mm/2, y)
                    rims[key] = max(rims.get(key, 0), diameter/4)
    for (x, y), r in rims.items():
        seen.add(((x, y-r), (x, y+r)))
    for p, q in sorted(seen):
        line(p, q, width=.18, dash=(1, .75))

    def section(y, row, code):
        x0 = 172
        txt(198, y-12, code+'–'+code, 5, bold=True)
        c.save()
        c.set_fill_rule(cairo.FILL_RULE_EVEN_ODD)
        c.rectangle(x0, y, 120, 20)
        profiles = []
        for u in (15, 45, 75, 105):
            x = x0+u
            half = []
            for a, b, d1, d2 in walls[u, row]:
                for p in ((d1/2, a), (d2/2, b)):
                    if not half or half[-1] != p:
                        half.append(p)
            outline = [(x-r, y+d) for r, d in half] + [(x+r, y+d) for r, d in reversed(half)]
            c.move_to(*outline[0])
            for p in outline[1:]:
                c.line_to(*p)
            c.close_path()
            profiles.append((x, half))
        c.clip()
        for i in range(-20, 122, 3):
            line((x0+i, y+20), (x0+i+20, y), width=.15)
        c.restore()
        for d in (0, 20):
            last = x0
            for x, half in profiles:
                if half[-1][1] < d:
                    continue
                r = half[0 if d == 0 else -1][0]
                line((last, y+d), (x-r, y+d), width=.46)
                last = x+r
            line((last, y+d), (x0+120, y+d), width=.46)
        for x in (x0, x0+120):
            line((x, y), (x, y+20), width=.46)
        for x, half in profiles:
            for sign in (-1, 1):
                line(*[(x+sign*r, y+d) for r, d in half], width=.46)
                if row == 15 and x-x0 in (45, 75):
                    end = 12 if x-x0 == 75 else 20
                    line((x+sign*5, y), (x+sign*5, y+end), (x+sign*4.25, y+end))
            if half[-1][1] < 20 and half[-1][0]:
                r, d = half[-1]
                line((x-r, y+d), (x+r, y+d), width=.46)
            line((x, y-2), (x, y+22), width=.16, dash=AXIS)
        return [p[0] for p in profiles]

    a, b, d, e = section(35, 75, 'C')
    depth(d, 35, walls[75, 75][-1][1], 20, 13, '(5.60)')
    for x in (130, 140):
        line((x, 175), (x, 166))
    line((130, 168), (140, 168))
    arrow(130, 168, 1, 0)
    arrow(140, 168, -1, 0)
    txt(146, 168, '20', 3.8)
    a, b, d, e = section(98, 45, 'B')
    depth(b+3.5, 98, 0, 3.5, 7, '(3.50)')
    bevel(d-7.5, 100, d-9, 85, 'Ø15')
    bevel(d-5, 104, d-8, 128, 'Ø10')
    bevel(d+3, 114, d+7, 128, 'Ø6 贯穿')
    depth(d+5, 98, 0, 4, 8, '4')
    depth(d+3, 98, 0, 10, 16, '10')
    bevel(e+5, 98, e+8, 87, 'Ø10')
    bevel(e+4, 118, e+8, 128, 'Ø8')
    a, b, d, e = section(166, 15, 'A')
    depth(d, 166, walls[75, 15][-1][1], 20, 12, '(1.45)')
    bevel(e-7, 167, e-9, 145, 'Ø14')
    bevel(e-4, 177, e+2, 149, 'Ø8')
    depth(e+7, 166, 0, 4, 5, '4')
    depth(e+4, 166, 0, 14, 13, '14')
    bevel(e-5.5, 171.5, e-18, 155, '90°')
    bevel(e-2, 181.2, e-6, 196, '118°')
    depth(e, 166, walls[105, 15][-1][1], 20, 11, '(3.60)')

    # Design semantics come from the fixture, not the measured diameters.
    txt(352, 55, '孔位及加工要求   /   mm', 4.5, bold=True)
    top, pitch_y = 60, 12
    end_y = top + 13*pitch_y
    edges = (302, 315, 325, 335, 402)
    for x in edges:
        line((x, top), (x, end_y), width=.3)
    for i in range(14):
        line((302, top+i*pitch_y), (402, top+i*pitch_y), width=.36 if i in (0,1,5,9,13) else .2)
    for x, title in zip((308.5, 320, 330, 368.5), ('孔号','X','Y','加工要求')):
        txt(x, top+pitch_y/2, title, 3.8, bold=True)
    for i, row in enumerate(design):
        y = top+(1.5+i)*pitch_y
        for x, value in zip((308.5, 320, 330), row[:3]):
            txt(x, y, value, 3.8)
        name, _, _, _, face, end, dia, length, kind, major, pitch, eff, fit, _, tip, sink, angle, *_ = row
        callout = f'Ø{dia} '
        if kind == 'pin':
            callout += f'{fit} 销孔'
        if kind == 'thread':
            callout = f'M{major}×{pitch}–{fit} '
        callout += '贯穿' if end=='through' else '深 '+(eff if kind=='thread' else length)
        sub = ''
        if name in ('H07', 'H08', 'H12'):
            callout = {'H07':'阶梯孔  见 B–B','H08':'锥孔  (1:10)  见 B–B','H12':'锥底台肩孔  见 A–A'}[name]
        elif row[20] != '-':
            large, depth_mm = row[20].split('@')
            sub = ('反面' if face=='back' else '正面')+f'沉孔 Ø{large} 深 {depth_mm}'
        elif kind == 'thread':
            sub = '底孔 Ø'+dia+(' 贯穿' if end=='through' else f' 深 {length}  /  {tip}°')
        elif sink != '0':
            sub = f'正面沉头 Ø{sink} × {angle}°'
        elif end=='blind':
            sub = '平底' if tip=='0' else '钻尖 '+tip+'°'
        txt(368.5, y-(2.85 if sub else 0), callout, 3.8)
        if sub:
            txt(368.5, y+2.85, sub, 3.7)
    txt(352, end_y+4.5, '坐标原点 O 在主视图左下角。', 3.6)
    txt(352, end_y+10.5, '除反面沉孔外均从正面加工，深度自入口面计。', 3.6)
    c.restore()
