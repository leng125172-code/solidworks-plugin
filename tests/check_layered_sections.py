"""Measure full material sections through the B01-B10 plate, independently of site profiles."""
import argparse
import csv
import io
from math import hypot, isclose, sqrt
from pathlib import Path

import FreeCAD
import Part

EXAMPLES = Path(__file__).resolve().parents[1] / 'examples'
TARGET = EXAMPLES / 'slot-sections.csv'


def require(ok, message):
    if not ok:
        raise ValueError(message)


def close(a, b):
    return isclose(a, b, abs_tol=1e-7, rel_tol=1e-10)


def section(plate, x0, x1):
    # Extend the cutting face beyond all four edges to avoid coincident trim
    # boundaries. Its trace at the stock limits is (x0, 0) to (x1, 160).
    slope = (x1 - x0) / 160
    points = [FreeCAD.Vector(x0 + slope*y, y, z)
              for y, z in ((-1, -1), (161, -1), (161, 17), (-1, 17), (-1, -1))]
    plane = Part.Face(Part.makePolygon(points))
    material = plate.common(plane).removeSplitter()
    require(material.isValid() and material.Faces and not material.Solids, 'invalid section')
    require(all(isinstance(f.Surface, Part.Plane) and f.Area > 0 for f in material.Faces),
            'invalid material face')
    require(all(close(v.Point.x, x0 + v.Point.y*slope) for v in material.Vertexes),
            'section left the cutting plane')
    area = sum(f.Area for f in material.Faces)
    require(0 < area < 16*hypot(x1-x0, 160) and close(area, material.Area),
            'unexpected section area')
    require(close(area + plane.cut(plate).Area, plane.Area), 'inconsistent material and void areas')
    return (x0, 0, x1, 160, area), len(material.Faces)


def measure():
    plate = Part.read(str(EXAMPLES / 'slot-plate.step'))
    require(plate.isValid() and len(plate.Solids) == 1 and plate.Solids[0].isClosed(), 'invalid STEP')
    box = plate.BoundBox
    bounds = (box.XMin, box.YMin, box.ZMin, box.XMax, box.YMax, box.ZMax)
    require(all(close(v, target) for v, target in zip(bounds, (0, 0, 0, 150, 160, 16))),
            'expected stock-local 150 x 160 x 16 plate')
    traces = [(25, 25), (75, 75), (125, 125), (75 + 100/sqrt(3), 75 - 60/sqrt(3))]
    output = io.StringIO()
    writer = csv.writer(output, lineterminator='\n')
    writer.writerow(('x0', 'y0', 'x1', 'y1', 'area', 'faces'))
    for x0, x1 in traces:
        values, faces = section(plate, x0, x1)
        writer.writerow([f'{value:.10f}' for value in values] + [faces])
    return output.getvalue()


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--write', action='store_true', help='refresh measured section data')
    args = parser.parse_args()
    measured = measure()
    if args.write:
        TARGET.write_text(measured, encoding='utf-8')
    require(TARGET.read_text(encoding='utf-8') == measured, 'slot sections differ from STEP measurements')
    print('PASS B01-B10 plate: three vertical traces and one 120-degree trace, area and face count')
