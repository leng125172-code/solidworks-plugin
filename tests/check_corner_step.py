"""Read back G09's four reliefs and cut sections inside and beyond the pocket."""
from math import isclose, pi, sqrt
from pathlib import Path

import FreeCAD
import Part

SOURCE = Path(__file__).resolve().parents[1] / 'examples/grooves/corner.step'
V = FreeCAD.Vector
CENTRES = [(x, y) for x in (13, 53) for y in (-12, 12)]
AREA = 40*24 + 4*(3/4)*pi*3**2


def require(condition, label):
    if not condition:
        raise ValueError(label)


def check(actual, expected, label):
    require(isclose(actual, expected, abs_tol=1e-7, rel_tol=1e-9),
            f'{label}: {actual} != {expected}')


def contour(wire, z):
    require(wire.isClosed(), 'open relief profile')
    check(Part.Face(wire).Area, AREA, 'relieved area')
    check(wire.Length, 2*(34+18)+18*pi, 'relieved perimeter')
    lines = [e for e in wire.Edges if isinstance(e.Curve, Part.Line)]
    arcs = [e for e in wire.Edges if isinstance(e.Curve, Part.Circle)]
    require(len(lines) == 4 and len(lines)+len(arcs) == len(wire.Edges), 'profile primitives')
    for a, b in ([(V(x, -9, z), V(x, 9, z)) for x in (13, 53)] +
                 [(V(16, y, z), V(50, y, z)) for y in (-12, 12)]):
        require(any(all(any((p-v.Point).Length < 1e-7 for v in e.Vertexes)
                        for p in (a, b)) for e in lines), f'missing wall {a} to {b}')
    # At the two right corners STEP splits a 270-degree arc at its seam.
    for x, y in CENTRES:
        group = [e for e in arcs if (e.Curve.Center-V(x, y, z)).Length < 1e-7]
        check(sum(e.Length for e in group), 4.5*pi, 'three-quarter relief')
        for edge in group:
            check(edge.Curve.Radius, 3, 'relief radius')
            check(abs(edge.Curve.Axis.z), 1, 'relief axis')
            p = edge.valueAt((edge.FirstParameter+edge.LastParameter)/2)
            require((p.x-x)*(x-33) > 0 or (p.y-y)*y > 0, 'inward relief arc')


def section(solid, y, openings):
    plane = Part.Face(Part.makePolygon([V(x, y, z) for x, z in
                      [(-1, -1), (67, -1), (67, 17), (-1, 17), (-1, -1)]]))
    cut = solid.common(plane).removeSplitter()
    require(cut.isValid() and len(cut.Faces) == 1 and len(cut.Wires) == 1, 'section topology')
    check(cut.Area, 66*16 - 10*sum(b-a for a, b in openings), 'section material')
    points = [(0, 0), (0, 16)]
    for a, b in openings:
        points.extend([(a, 16), (a, 6), (b, 6), (b, 16)])
    points.extend([(66, 16), (66, 0)])
    require(len(cut.Edges) == len(points) and all(isinstance(e.Curve, Part.Line)
            for e in cut.Edges), 'section edges')
    for x, z in points:
        require(sum((v.Point-V(x, y, z)).Length < 1e-7 for v in cut.Vertexes) == 1,
                f'section vertex {(x, y, z)}')
    return cut.Area


def measure(solid):
    require(solid.ShapeType == 'Solid' and solid.isValid() and solid.isClosed(), 'invalid block')
    box = solid.BoundBox
    for v, limit in zip((box.XMin, box.XMax, box.YMin, box.YMax, box.ZMin, box.ZMax),
                        (0, 66, -20, 20, 0, 16)):
        check(v, limit, 'stock bounds')
    flats = sorted((f for f in solid.Faces if isinstance(f.Surface, Part.Plane) and
                    abs(f.normalAt(0, 0).z) > .999999), key=lambda f: f.BoundBox.ZMin)
    require(len(flats) == 3, 'bottom, floor and top')
    bottom, floor, top = flats
    check(bottom.Area, 66*40, 'intact bottom')
    check(top.Area, 66*40-AREA, 'top material')
    check(floor.Area, AREA, 'pocket floor')
    check(top.BoundBox.ZMin-floor.BoundBox.ZMax, 10, 'depth')
    require(len(floor.Wires) == 1 and len(top.Wires) == 2, 'single blind pocket')
    contour(floor.OuterWire, 6)
    contour(next(w for w in top.Wires if not w.isSame(top.OuterWire)), 16)
    walls = [f for f in solid.Faces if isinstance(f.Surface, Part.Cylinder)]
    require(len(walls) == 4, 'four relief walls')
    for wall in walls:
        check(wall.Area, 45*pi, 'relief wall area')
        check(wall.BoundBox.ZLength, 10, 'relief depth')
    check(solid.Volume, 66*40*16-10*AREA, 'block volume')
    centre = section(solid, 0, [(13, 53)])
    # One millimetre either side of the nominal wall avoids coincident cuts.
    d = sqrt(3**2-1)
    for sign in (-1, 1):
        inner = section(solid, sign*11, [(13-d, 53+d)])
        outer = section(solid, sign*13, [(x-d, x+d) for x in (13, 53)])
    print(f'PASS G09 floorArea={floor.Area:.9f} perimeter={floor.OuterWire.Length:.9f} '
          f'centre={centre:.9f} inner={inner:.9f} outer={outer:.9f} volume={solid.Volume:.9f}')


if __name__ == '__main__':
    measure(Part.read(str(SOURCE)))
