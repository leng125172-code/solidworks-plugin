"""TC-SLOT-02 synthetic STEP and measured cylinder edges, using FreeCAD Python."""
from argparse import ArgumentParser
import csv
from io import StringIO
from math import cos, sin, radians, isclose, pi
from pathlib import Path
from tempfile import TemporaryDirectory
import FreeCAD
import Part

V = FreeCAD.Vector
ROOT = Path(__file__).resolve().parents[1] / 'examples'
STOCK = (160, 120, 15)


def require(value, reason):
    if not value:
        raise ValueError(reason)


def point(degrees, radius=40, z=0):
    a = radians(degrees)
    return V(75 + radius*cos(a), 60 + radius*sin(a), z)


def build(path):
    """A through slot crossing the 0 degree boundary, with tangent R4 caps."""
    outer, inner = 44, 36
    p, q = 330, 440
    mid = (p+q)/2
    cap_end = point(q) + point(q+90, 4) - V(75, 60, 0)
    cap_start = point(p) + point(p-90, 4) - V(75, 60, 0)
    arcs = [(point(p, outer), point(mid, outer), point(q, outer)),
            (point(q, outer), cap_end, point(q, inner)),
            (point(q, inner), point(mid, inner), point(p, inner)),
            (point(p, inner), cap_start, point(p, outer))]
    wire = Part.Wire([Part.Arc(a, m, b).toShape() for a, m, b in arcs])
    cutter = Part.Face(wire).extrude(V(0, 0, STOCK[2]))
    plate = Part.makeBox(*STOCK).cut(cutter)
    require(plate.isValid() and len(plate.Solids) == 1, 'invalid generated plate')
    plate.exportStep(str(path))


def near(a, b):
    return isclose(a, b, rel_tol=1e-8, abs_tol=1e-6)


def measure(path):
    """Reopen the exchanged solid. No constructed wire or feature data is reused."""
    plate = Part.read(str(path))
    require(plate.isValid() and len(plate.Solids) == 1 and plate.Solids[0].isClosed(), 'invalid plate')
    box = plate.BoundBox
    require(all(near(a, b) for a, b in zip((box.XMin, box.YMin, box.ZMin,
            box.XMax, box.YMax, box.ZMax), (0, 0, 0, *STOCK))), 'wrong plate extent')
    cut = Part.makeBox(*STOCK).cut(plate)
    require(cut.isValid() and len(cut.Solids) == 1 and cut.Solids[0].isClosed(), 'not one slot')
    area = 40 * radians(110) * 8 + pi * 4**2
    require(near(cut.Volume, area*15), 'wrong cut volume')
    for z in (0.1, 7.5, 14.9):
        for a in (330, 350, 0, 25, 60, 80):
            for radius in (35, 37, 40, 43, 45):
                inside = plate.isInside(point(a, radius, z), 1e-7, False)
                require(inside == (radius < 36 or radius > 44), 'wrong width or penetration')
        for angle, direction in ((330, -1), (440, 1)):
            tangent = point(angle+90*direction, 1) - V(75, 60, 0)
            for delta in (3.9, 4.1):
                pos = point(angle, 40, z) + tangent * delta
                require(plate.isInside(pos, 1e-7, False) == (delta > 4), 'bad rounded end')
        for a in (90, 180, 320):
            require(plate.isInside(point(a, 40, z), 1e-7, False), 'wrong sweep or position')
    caps = []
    walls = []
    for face in cut.Faces:
        surface = face.Surface
        if isinstance(surface, Part.Plane):
            require(near(abs(surface.Axis.z), 1) and near(face.Area, area), 'unexpected plane')
            caps.append((face.CenterOfMass.z, face.Area))
            continue
        require(isinstance(surface, Part.Cylinder) and near(abs(surface.Axis.z), 1), 'unexpected wall')
        rows = []
        for edge in face.Edges:
            curve = edge.Curve
            if isinstance(curve, Part.Line):
                require(near(edge.BoundBox.ZLength, 15) and near(edge.Length, 15), 'unexpected wall edge')
                continue
            require(isinstance(curve, Part.Circle) and near(curve.Radius, surface.Radius)
                    and near(abs(curve.Axis.z), 1), 'unverified rim')
            lo, hi = edge.ParameterRange
            a, b, m = (edge.valueAt(t) for t in (lo, hi, (lo+hi)/2))
            require(near(a.z, b.z) and near(a.z, m.z) and (near(a.z, 0) or near(a.z, 15)), 'bad level')
            rows.append((a.z, a.x, a.y, b.x, b.y, m.x, m.y, curve.Center.x, curve.Center.y, face.Area))
        require(rows, 'missing arcs')
        walls.append(sorted(rows))
    require(len(caps) == 2 and near(min(caps)[0], 0) and near(max(caps)[0], 15), 'missing end faces')
    out = StringIO()
    writer = csv.writer(out, lineterminator='\n')
    writer.writerow('wallId,zMm,x1,y1,x2,y2,midX,midY,cx,cy,wallAreaMm2,capAreaMm2,cutVolumeMm3'.split(','))
    for i, wall in enumerate(sorted(walls), 1):
        for row in wall:
            writer.writerow([i]+[round(v, 8) or 0 for v in (*row, min(caps)[1], cut.Volume)])
    return out.getvalue()


if __name__ == '__main__':
    parser = ArgumentParser()
    parser.add_argument('--write', action='store_true')
    args = parser.parse_args()
    csv_path = ROOT/'arc-slot-fragments.csv'
    with TemporaryDirectory() as temp:
        source = (ROOT if args.write else Path(temp))/'arc-slot.step'
        build(source)
        data = measure(source)
        if args.write:
            csv_path.write_text(data, encoding='utf-8')
        require(csv_path.read_text(encoding='utf-8') == data, 'reopened STEP geometry differs from fixture')
        local = ROOT/'arc-slot.step'
        if not args.write and local.exists():
            require(measure(local) == data, 'local STEP differs from reconstructed geometry')
    print('PASS TC-SLOT-02 R40 x 110 deg, width 8, through 15, 111 material checks per solid')
