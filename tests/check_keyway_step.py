"""Measure the closed G04 keyway from STEP, including two real centre sections."""
from math import asin, cos, isclose, pi, sqrt
from pathlib import Path

import FreeCAD
import Part

SOURCE = Path(__file__).resolve().parents[1] / 'examples/grooves/key.step'
V = FreeCAD.Vector


def require(condition, label):
    if not condition:
        raise ValueError(label)


def check(actual, expected, label, rel=1e-9):
    require(isclose(actual, expected, abs_tol=1e-7, rel_tol=rel),
            f'{label}: {actual} != {expected}')


def vertices(face, points):
    require(len(face.Vertexes) == len(face.Edges) == len(points), 'unexpected section topology')
    for p in points:
        require(sum((v.Point-p).Length < 1e-7 for v in face.Vertexes) == 1, f'missing vertex {p}')


def section(solid, transverse):
    def at(u, z):
        return V(33, u, z) if transverse else V(u, 0, z)
    plane = Part.Face(Part.makePolygon([at(u, z) for u, z in
                      [(-20, -20), (70, -20), (70, 20), (-20, 20), (-20, -20)]]))
    result = solid.common(plane).removeSplitter()
    require(result.isValid() and not result.Solids and len(result.Faces) == 1, 'section material')
    check(result.Area + plane.cut(solid).Area, plane.Area, 'section balance')
    return result.Faces[0]


def measure(solid):
    require(solid.ShapeType == 'Solid' and solid.isValid() and solid.isClosed(), 'invalid shaft')
    caps = [f for f in solid.Faces if isinstance(f.Surface, Part.Plane) and abs(f.normalAt(0, 0).x) > .999999]
    require(len(caps) == 2, 'shaft ends')
    stock = Part.makeCompound(caps).BoundBox
    for value, limit in zip((stock.XMin, stock.XMax, stock.YMin, stock.YMax, stock.ZMin, stock.ZMax),
                            (0, 66, -16, 16, -16, 16)):
        check(value, limit, 'stock bounds')
    floors = [f for f in solid.Faces if isinstance(f.Surface, Part.Plane) and f.normalAt(0, 0).z > .999999]
    require(len(floors) == 1, 'single floor')
    floor = floors[0]
    check(floor.BoundBox.ZLength, 0, 'flat floor')
    bottom = floor.BoundBox.ZMin
    depth = stock.ZMax-bottom
    check(depth, 4, 'depth from crown')
    # STEP splits the right semicircle at the cylinder seam.
    vertices(floor, [V(x, y, 12) for x in (15, 51) for y in (-4, 4)] + [V(55, 0, 12)])
    rails = [e for e in floor.Edges if isinstance(e.Curve, Part.Line)]
    arcs = sorted((e for e in floor.Edges if isinstance(e.Curve, Part.Circle)), key=lambda e: e.Curve.Center.x)
    require(len(rails) == 2 and len(arcs) == 3, 'closed keyway')
    for rail in rails:
        check(rail.Length, 36, 'straight rail')
    for x in (15, 51):
        pieces = [arc for arc in arcs if (arc.Curve.Center-V(x, 0, 12)).Length < 1e-7]
        check(sum(arc.Length for arc in pieces), 4*pi, 'half circle')
        for arc in pieces:
            check(arc.Curve.Radius, 4, 'end radius')
            mid = arc.valueAt((arc.FirstParameter+arc.LastParameter)/2)
            require((mid.x-x)*(x-33) > 0, 'arc must face outward')
    check(floor.Area, 36*8+16*pi, 'floor area')
    check(floor.BoundBox.XLength, 44, 'tip to tip')

    axial = section(solid, False)
    vertices(axial, [V(x, 0, z) for x in (0, 66) for z in (-16, 16)] +
             [V(x, 0, z) for x in (11, 55) for z in (12, 16)])
    require(all(isinstance(e.Curve, Part.Line) for e in axial.Edges), 'axial outline')
    check(axial.Area, 66*32-44*4, 'axial area')

    cross = section(solid, True)
    radius, half = 16, 4
    chord_z = sqrt(radius**2-half**2)
    vertices(cross, [V(33, y, z) for y in (-4, 4) for z in (12, chord_z)])
    lines = sorted(e.Length for e in cross.Edges if isinstance(e.Curve, Part.Line))
    rounds = [e for e in cross.Edges if isinstance(e.Curve, Part.Circle)]
    require(len(lines) == 3 and len(rounds) == 1, 'transverse outline')
    for actual, expected in zip(lines, (chord_z-bottom, chord_z-bottom, 8)):
        check(actual, expected, 'side wall and width')
    check(rounds[0].Curve.Radius, radius, 'stock radius')
    check(cross.Area, pi*radius**2-(half*chord_z+radius**2*asin(half/radius)-8*bottom), 'transverse area')

    # Integrate the variable removed height across the stadium, y = half*sin(t).
    # STEP stores the intersection curves approximately, hence the volume tolerance.
    count = 4096
    dt = pi/(2*count)
    removed = 0
    for i in range(count):
        dx = half*cos((i+.5)*dt)
        removed += (36+2*dx)*(sqrt(chord_z**2+dx**2)-bottom)*dx*2*dt
    check(solid.Volume, pi*radius**2*66-removed, 'keyed shaft volume', rel=1e-7)
    print(f'PASS G04 crownDepth={depth:g} wall={lines[0]:.9f} length={floor.BoundBox.XLength:g} '
          f'floorArea={floor.Area:.9f} axial={axial.Area:.9f} transverse={cross.Area:.9f} '
          f'volume={solid.Volume:.9f}')


if __name__ == '__main__':
    measure(Part.read(str(SOURCE)))
