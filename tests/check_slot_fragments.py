"""Measure unmerged trimmed circular edges of vertical walls in the slot plate STEP."""
import argparse
from collections import Counter
import csv
import io
from math import isclose, pi
from pathlib import Path

import FreeCAD
import Part

EXAMPLES = Path(__file__).resolve().parents[1] / 'examples'
TARGET = EXAMPLES / 'slot-fragments.csv'


def require(ok, message):
    if not ok:
        raise ValueError(message)


def close(a, b):
    return isclose(a, b, rel_tol=1e-9, abs_tol=1e-7)


def fragments(face):
    cylinder = face.Surface
    require(close(abs(cylinder.Axis.z), 1), 'tilted cylinder')
    rows = []
    lengths = Counter()
    for edge in face.Edges:
        curve = edge.Curve
        if isinstance(curve, Part.Line):
            require(close(edge.BoundBox.ZLength, edge.Length), 'nonvertical wall edge')
            continue
        require(isinstance(curve, Part.Circle) and close(abs(curve.Axis.z), 1), 'expected horizontal arc')
        require(close(curve.Radius, cylinder.Radius) and close(curve.Center.x, cylinder.Center.x)
                and close(curve.Center.y, cylinder.Center.y), 'mismatched wall and edge circle')
        start, end = edge.ParameterRange
        # The midpoint of the trimmed parameter interval distinguishes opposite arcs.
        a, b, m = (edge.valueAt(t) for t in (start, end, (start + end) / 2))
        require(close(a.z, b.z) and close(a.z, m.z) and close(a.z, curve.Center.z), 'bad arc height')
        require(close(end - start, pi / 2) or close(end - start, pi), 'unexpected trimmed sweep')
        z = round(a.z, 10)
        lengths[z] += edge.Length
        rows.append(tuple(round(v, 10) for v in
                          (z, a.x, a.y, b.x, b.y, m.x, m.y, curve.Center.x, curve.Center.y, face.Area)))
    require(len(lengths) == 2 and len(face.Edges) == len(rows) + 2, 'missing wall boundaries')
    low, high = sorted(lengths)
    for length in lengths.values():
        require(close(length * (high - low), face.Area), 'wall area and trimmed arc lengths disagree')
    return sorted(rows)


def measure():
    plate = Part.read(str(EXAMPLES / 'slot-plate.step'))
    require(plate.isValid() and len(plate.Solids) == 1 and plate.Solids[0].isClosed(), 'invalid STEP')
    # Keep the raw boolean topology. Removing splitters would erase the regression.
    removed = Part.makeBox(150, 160, 16).cut(plate)
    require(removed.isValid() and len(removed.Solids) == 11, 'expected eleven connected cuts')
    walls = []
    for solid in removed.Solids:
        for face in solid.Faces:
            if isinstance(face.Surface, Part.Cylinder):
                walls.append(fragments(face))
            else:
                require(isinstance(face.Surface, Part.Plane), 'unexpected wall geometry')
    require(Counter(map(len, walls)) == {2: 14, 4: 9}, 'expected 14 intact and 9 split cylinder walls')
    data = io.StringIO()
    writer = csv.writer(data, lineterminator='\n')
    writer.writerow(('wall', 'z', 'ax', 'ay', 'bx', 'by', 'mx', 'my', 'cx', 'cy', 'area'))
    for index, rows in enumerate(sorted(walls), 1):
        writer.writerows((index, *row) for row in rows)
    return data.getvalue()


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--write', action='store_true', help='refresh the measured fragment CSV')
    args = parser.parse_args()
    measured = measure()
    if args.write:
        TARGET.write_text(measured, encoding='utf-8')
    require(TARGET.read_text(encoding='utf-8') == measured, 'slot fragment CSV differs from measured STEP')
    print('PASS 11 removed solids, 23 cylinder walls including 9 split walls, 64 trimmed arcs')
