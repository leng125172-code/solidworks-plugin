"""Hidden-line views of the five print references, generated offline by FreeCAD.

Use SW_PRINT_FREECAD_PYTHON=/path/to/FreeCAD/usr/bin/python for a custom
extracted AppImage. The drawing process only needs pycairo. H13 represents
the two M10 pilot bores geometrically; its thread specifications belong in
the design callouts, never in the hidden-line projection.
"""
import csv
from functools import lru_cache
import json
from math import isfinite, pi, sqrt
import os
from pathlib import Path
import subprocess

KINDS = ('holes', 'bores', 'dual', 'triple', 'h13')


def size(kind):
    if kind not in KINDS:
        raise ValueError(kind)
    return (120, 90, 20) if kind == 'h13' else (80, 50, 8)


def bounds(kind, scale=1):
    """Full projected outline in paper mm, excluding the outside half-stroke."""
    w, h, t = size(kind)
    return (w+t)*scale/sqrt(2), (w+2*h+t)*scale/sqrt(6)


def _features(kind):
    # X,Y from lower left, depths from front, diameters at start and end.
    # DrawingTrial.cs / BoreTrial.cs / SlotTrial.cs before width edits.
    if kind == 'h13':
        with (Path(__file__).resolve().parents[1]/'examples/sections.csv').open() as f:
            rows = csv.reader(f)
            next(rows)
            bores = [tuple(map(float, row)) for row in rows]
        if len({b[:2] for b in bores}) != 12:
            raise ValueError('H13 section schedule')
        return bores, []
    if kind == 'holes':
        return ([(20+5*i, 20+5*i, 0, 8, 3, 3) for i in range(6)] +
                [(20, 45, 0, 8, 5, 5)]), []
    if kind == 'bores':
        return [(13,38,0,3,8,8), (13,38,3,8,4,4),
                (30,38,0,3,8,8), (30,38,3,8,4,4),
                (50,38,0,5,4,4), (50,38,5,8,8,8),
                (67,38,0,4,8,8), (67,38,4,8,4,4),
                (13,12,0,3,10,10), (13,12,3,8,4,4),
                (30,12,0,8,4,4), (50,12,0,3,4,4)], []
    # Slot endpoints are arc centres, followed by the width.
    if kind == 'dual':
        return [(15,35,0,8,6,6), (27,35,0,8,6,6)], [
            (15,15,27,15,10), (40,15,40,35,10)]
    if kind == 'triple':
        return [(15,15,0,8,6,6), (15,35,0,8,6,6)], [
            (27,15,27,35,10), (55,15,55,35,10), (70,15,70,35,8)]
    raise ValueError(kind)


def _project(kind):
    import FreeCAD
    import Part
    import TechDraw
    v = FreeCAD.Vector
    w, h, t = size(kind)
    part = Part.makeBox(w, h, t)
    volume = w*h*t
    bores, slots = _features(kind)
    for x, y, a, b, d, end in bores:
        args = (b-a, v(x,y,t-a), v(0,0,-1))
        cutter = (Part.makeCylinder(d/2,*args) if d == end else
                  Part.makeCone(d/2,end/2,*args))
        part = part.cut(cutter)
        volume -= pi*(d*d+d*end+end*end)*(b-a)/12
    for x,y,x2,y2,d in slots:
        dx, dy, r = x2-x, y2-y, d/2
        middle = (Part.makeBox(dx,d,t,v(x,y-r,0)) if dx else
                  Part.makeBox(d,dy,t,v(x-r,y,0)))
        for cx, cy in [(x,y), (x2,y2)]:
            middle = middle.fuse(Part.makeCylinder(r,t,v(cx,cy,0)))
        part = part.cut(middle.removeSplitter())
        volume -= (pi*r*r + (dx+dy)*d)*t
    if not part.isValid() or len(part.Solids)!=1 or abs(part.Volume-volume)>1e-4:
        raise ValueError(f'{kind} invalid solid or machining volume')
    paths = []
    # FreeCAD TechDraw returns visible sharp/outline, hidden sharp/outline.
    # X points down-right, Y straight up, inward depth up-right on the page.
    for i, group in enumerate(TechDraw.project(part,v(1,1,1))):
        for edge in group.Edges:
            if edge.Length < 1e-6:
                continue
            paths.append((i>=2, [(p.x,-p.y) for p in edge.discretize(Deflection=.01)]))
    return paths


@lru_cache(maxsize=1)
def _load():
    exe = Path(os.environ.get('SW_PRINT_FREECAD_PYTHON',
               Path.home()/'.local/opt/freecad/1.1.4/squashfs-root/usr/bin/python'))
    if not exe.is_file():
        raise FileNotFoundError('Set SW_PRINT_FREECAD_PYTHON to the FreeCAD bundled Python')
    lib = str(exe.parent.parent/'lib')
    env = dict(os.environ, PYTHONPATH=lib, LD_LIBRARY_PATH=lib, PYTHONDONTWRITEBYTECODE='1')
    out = subprocess.check_output([str(exe),str(Path(__file__).resolve())],env=env,
                                  timeout=120, text=True)
    data = json.loads(out)
    for kind in KINDS:
        paths = data[kind]
        x,y = zip(*(point for _, pts in paths for point in pts))
        spans = max(x)-min(x), max(y)-min(y)
        if (not all(isfinite(z) for axis in (x,y) for z in axis)
                or {hidden for hidden,_ in paths} != {True, False}
                or any(abs(a-b)>1e-4 for a,b in zip(spans,bounds(kind)))):
            raise ValueError(f'{kind} incomplete hidden-line projection')
        data[kind] = paths, (max(x)+min(x))/2, (max(y)+min(y))/2
    return data


def draw(c, kind, center_x, center_y, scale):
    """Place an unlabelled isometric view into an existing millimetre context."""
    if scale<=0 or not isfinite(scale):
        raise ValueError('isometric scale')
    paths, ox, oy = _load()[kind]
    c.save()
    try:
        c.translate(center_x,center_y)
        for hidden, pts in sorted(paths, key=lambda item: not item[0]):
            c.set_line_width(.17 if hidden else .36)
            c.set_dash((1.15,.75) if hidden else ())
            c.new_path()
            for x,y in pts:
                c.line_to((x-ox)*scale,(y-oy)*scale)
            c.stroke()
    finally:
        c.restore()


if __name__ == '__main__':
    print(json.dumps({name:_project(name) for name in KINDS},allow_nan=False))
