"""Read both X end loops of the G02/G03 STEP fixtures using FreeCAD Python."""
import argparse
import csv
import io
from math import isclose, sqrt
from pathlib import Path

import FreeCAD
import Part

EXAMPLES = Path(__file__).resolve().parents[1] / 'examples'
OUTPUT = EXAMPLES / 'undercut-sections.csv'


def require(ok, detail):
    if not ok:
        raise ValueError(detail)


def measure(name, contour):
    solid = Part.read(str(EXAMPLES / 'grooves' / (name + '.step')))
    require(len(solid.Solids) == 1 and solid.isValid() and solid.Solids[0].isClosed(), name)
    require(len(solid.Faces) == len(contour) + 2 and
            all(isinstance(f.Surface, Part.Plane) and len(f.Wires) == 1 for f in solid.Faces) and
            all(isinstance(e.Curve, Part.Line) for e in solid.Edges), name + ' prism topology')
    # Check the full cycle, allowing each end a different seam and winding.
    edges = set()
    for a, b in zip(contour, contour[1:] + contour[:1]):
        edges.add(frozenset((a, b)))
    area = abs(sum(y*z2-z*y2 for (y, z), (y2, z2) in zip(contour, contour[1:] + contour[:1]))) / 2
    require(isclose(solid.Volume, 66 * area), name + ' volume')
    ends = sorted((f for f in solid.Faces if f.BoundBox.XLength < 1e-7), key=lambda f: f.CenterOfMass.x)
    require(len(ends) == 2, name + ' end count')
    for index, face in enumerate(ends):
        require(isclose(face.Area, area), name + ' end area')
        points = [v.Point for v in face.OuterWire.OrderedVertexes]
        require(len(points) == len(contour) and all(abs(p.x-66*index) < 1e-7 for p in points), name + ' end')
        actual = [(round(p.y, 8), round(p.z, 8)) for p in points]
        require({frozenset((a, b)) for a, b in zip(actual, actual[1:] + actual[:1])} == edges, name + ' profile')
        for i, p in enumerate(points):
            yield name, index, i, round(p.x, 8), round(p.y, 10), round(p.z, 10), round(solid.Volume, 8)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--write', action='store_true', help='refresh measured end-loop CSV')
    args = parser.parse_args()
    d = round(6 + 8 / sqrt(3), 8)
    plate = [(20, 16), (20, 0), (-20, 0), (-20, 16)]
    tee = [(-5, 16), (-5, 10), (-10, 10), (-10, 5), (10, 5), (10, 10), (5, 10), (5, 16)]
    dove = [(-6, 16), (-d, 8), (d, 8), (6, 16)]
    data = io.StringIO()
    writer = csv.writer(data, lineterminator='\n')
    writer.writerow(('case', 'end', 'vertex', 'x', 'y', 'z', 'volume'))
    for name, cut in [('tee', tee), ('dovetail', dove)]:
        writer.writerows(measure(name, cut + plate))
    if args.write:
        OUTPUT.write_text(data.getvalue(), encoding='utf-8')
    require(OUTPUT.read_text(encoding='utf-8') == data.getvalue(), 'undercut STEP or CSV changed')
    print('PASS G02/G03: 2 STEP prisms, 4 measured end loops, 40 vertices')


if __name__ == '__main__':
    main()
