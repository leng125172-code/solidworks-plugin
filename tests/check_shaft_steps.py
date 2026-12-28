"""Extract complete external cylindrical bands from G05, G07 and G08 STEP solids."""
import argparse
import csv
import io
from math import isclose, pi
from pathlib import Path

import FreeCAD
import Part

ROOT = Path(__file__).resolve().parents[1]
TARGET = ROOT / 'tests/geometry/shaft-bands.csv'


def measure(name):
    solid = Part.read(str(ROOT / 'examples/grooves' / (name + '.step')))

    def require(condition, reason):
        if not condition:
            raise ValueError(f'{name}: {reason}')

    def check(actual, expected, label):
        require(isclose(actual, expected, abs_tol=1e-7, rel_tol=1e-9),
                f'{label} {actual} != {expected}')

    require(solid.ShapeType == 'Solid' and solid.isValid(), 'expected one valid solid')
    origin = solid.BoundBox.XMin
    bands, caps = [], []
    for face in solid.Faces:
        surface = face.Surface
        box = face.BoundBox
        x = box.XMin - origin
        require(isinstance(surface, (Part.Cylinder, Part.Plane)), 'unexpected surface')
        check(abs(surface.Axis.x), 1, 'shaft axis')
        if isinstance(surface, Part.Cylinder):
            check(surface.Center.y, 0, 'axis Y')
            check(surface.Center.z, 0, 'axis Z')
            diameter = 2 * surface.Radius
            check(face.Area, pi * diameter * box.XLength, 'complete cylindrical band')
            bands.append((x, box.XMax - origin, diameter))
        else:
            check(box.XLength, 0, 'plane perpendicular to shaft')
            caps.append((x, face.Area))

    bands.sort()
    caps.sort()
    require(len(bands) >= 3 and len(caps) == len(bands) + 1, 'missing shoulders or end caps')
    end = previous = volume = 0
    for (x, stop, diameter), (at, area) in zip(bands, caps):
        check(x, end, 'band continuity')
        check(at, x, 'shoulder position')
        check(area, pi * abs(diameter**2 - previous**2) / 4, 'shoulder area')
        volume += pi * diameter**2 * (stop - x) / 4
        end, previous = stop, diameter
    check(end, solid.BoundBox.XLength, 'shaft length')
    check(caps[-1][0], end, 'right end')
    check(caps[-1][1], pi * previous**2 / 4, 'right cap area')
    check(solid.Volume, volume, 'solid volume')
    for band in bands:
        yield [name, *(format(v, '.14g') for v in (*band, solid.Volume))]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--write', action='store_true', help='regenerate the C# fixture')
    args = parser.parse_args()
    data = io.StringIO()
    rows = csv.writer(data, lineterminator='\n')
    rows.writerow(['case', 'start', 'end', 'diameter', 'volume'])
    for name in ('clip', 'relief', 'oil'):
        rows.writerows(measure(name))
    if args.write:
        TARGET.write_text(data.getvalue(), encoding='ascii')
    if TARGET.read_text(encoding='ascii') != data.getvalue():
        raise ValueError('shaft-bands.csv does not match the STEP measurements')
    print('PASS G05 G07 G08 STEP bands, caps, volumes and CSV')


if __name__ == '__main__':
    main()
