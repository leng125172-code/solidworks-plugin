"""Measure G06 and its reversed machining face using real axial cuts of the STEP."""
from math import isclose, pi
from pathlib import Path

import FreeCAD
import Part

SOURCE = Path(__file__).resolve().parents[1] / 'examples/grooves/seal.step'
V = FreeCAD.Vector


def require(condition, label):
    if not condition:
        raise ValueError(label)


def check(value, expected, label):
    require(isclose(value, expected, abs_tol=1e-7, rel_tol=1e-9),
            f'{label}: {value} != {expected}')


def measure(solid, rear):
    require(solid.ShapeType == 'Solid' and solid.isValid() and solid.isClosed(), 'invalid seat')
    mouth, floor, base, normal = (0, 3, 12, -1) if rear else (12, 9, 0, 1)
    walls, caps = [], []
    for face in solid.Faces:
        surface = face.Surface
        box = face.BoundBox
        require(isinstance(surface, (Part.Cylinder, Part.Plane)), 'unexpected surface')
        check(abs(surface.Axis.z), 1, 'seat axis')
        if isinstance(surface, Part.Cylinder):
            check(surface.Center.x, 0, 'wall X')
            check(surface.Center.y, 0, 'wall Y')
            check(face.Area, 2*pi*surface.Radius*box.ZLength, 'full wall')
            walls.append((surface.Radius, box.ZMin, box.ZMax))
        else:
            require(len(face.Edges) == 2 and all(isinstance(e.Curve, Part.Circle)
                    and e.isClosed() for e in face.Edges), 'annular face')
            inner, outer = sorted(e.Curve.Radius for e in face.Edges)
            check(face.Area, pi*(outer**2-inner**2), 'annular area')
            caps.append((inner, outer, box.ZMin, face.normalAt(0, 0).z))

    lo, hi = sorted((mouth, floor))
    require(len(walls) == len(caps) == 4, 'unexpected wall or face count')
    for actual, expected in zip(sorted(walls), [(12, 0, 12), (20, lo, hi), (24, lo, hi), (31, 0, 12)]):
        for value, target in zip(actual, expected):
            check(value, target, 'radius and axial span')
    for actual, expected in zip(sorted(caps), [(12, 20, mouth, normal), (12, 31, base, -normal),
                                               (20, 24, floor, normal), (24, 31, mouth, normal)]):
        for value, target in zip(actual, expected):
            check(value, target, 'cap radii, depth and face direction')
    check(solid.Volume, pi*((31**2-12**2)*12-(24**2-20**2)*3), 'seat volume')

    # Intersect a finite XZ plane extending past the entire part, including the bore.
    plane = Part.Face(Part.makePolygon([V(x, 0, z) for x, z in
                      [(-35, -1), (35, -1), (35, 13), (-35, 13), (-35, -1)]]))
    section = solid.common(plane).removeSplitter()
    require(section.isValid() and not section.Solids and len(section.Faces) == 2, 'two material islands')
    areas = []
    for sign, face in zip((-1, 1), sorted(section.Faces, key=lambda f: f.CenterOfMass.x)):
        require(len(face.Edges) == len(face.Vertexes) == 8 and
                all(isinstance(e.Curve, Part.Line) for e in face.Edges), 'section outline')
        check(face.Area, 216, 'material island area')
        areas.append(face.Area)
        for r, z in [(12, base), (31, base), (31, mouth), (24, mouth),
                     (24, floor), (20, floor), (20, mouth), (12, mouth)]:
            require(sum((v.Point - V(sign*r, 0, z)).Length < 1e-7 for v in face.Vertexes) == 1,
                    f'wrong section vertex at {sign*r}, {z}')
    check(section.Area + plane.cut(solid).Area, plane.Area, 'section material and void balance')
    print(f'PASS G06 rear={rear} mouth={mouth} floor={floor} volume={solid.Volume:.9f} areas={areas}')


if __name__ == '__main__':
    seat = Part.read(str(SOURCE))
    measure(seat, False)
    measure(seat.mirror(V(0, 0, 6), V(0, 0, 1)), True)
