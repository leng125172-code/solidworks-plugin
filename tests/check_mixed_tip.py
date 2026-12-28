"""Round-trip the mixed pocket and opposing 118 degree drill points through STEP."""
from argparse import ArgumentParser
from math import isclose, pi, radians, tan
from pathlib import Path
from tempfile import TemporaryDirectory
import FreeCAD
import Part

V = FreeCAD.Vector
TIP = 5 / tan(radians(118 / 2))


def build():
    stock = Part.makeBox(100, 120, 16)
    pocket = Part.makeBox(40, 20, 10, V(30, 10, 6))
    plate = stock.cut(pocket)
    for y, entry, depth, direction in [(60, 16, 5, -1), (90, 0, 8, 1)]:
        axis = V(0, 0, direction)
        start = V(50, y, entry)
        wall = Part.makeCylinder(5, depth, start, axis)
        tip = Part.makeCone(5, 0, TIP, start + axis * depth, axis)
        plate = plate.cut(wall.fuse(tip))
    return plate


def check(solid):
    if not solid.isValid() or len(solid.Solids) != 1 or not isclose(
            solid.Volume, 184000 - 325*pi - 2*pi*25*TIP/3, abs_tol=1e-5):
        raise ValueError("mixed tip stock")
    section = solid.common(Part.makePlane(140, 40, V(50, -10, -10), V(1, 0, 0), V(0, 1, 0)))
    if len(section.Faces) != 1 or not isclose(section.Area, 1590 - 10*TIP, abs_tol=1e-5):
        raise ValueError("mixed tip section")

    def vertex(y, z):
        for v in section.Vertexes:
            if (v.Point - V(50, y, z)).Length < 1e-5:
                return v.Point
        raise ValueError(f"missing section vertex at {y}, {z}")

    for y, low, high in [(10, 6, 16), (30, 6, 16), (55, 11, 16),
                         (65, 11, 16), (85, 0, 8), (95, 0, 8)]:
        vertex(y, low)
        vertex(y, high)
    front = vertex(60, 11 - TIP)
    rear = vertex(90, 8 + TIP)
    # On-axis probes just before and beyond each point distinguish void from stock.
    for apex, direction in [(front, -1), (rear, 1)]:
        delta = V(0, 0, direction * 0.1)
        if solid.isInside(apex - delta, 1e-6, False) or not solid.isInside(apex + delta, 1e-6, False):
            raise ValueError(f"wrong drill direction at Y={apex.y}")
    print(f"PASS mixed tip STEP volume {solid.Volume:.6f}, axial area {section.Area:.6f}, "
          f"one island, front Z={front.z:.6f}, rear Z={rear.z:.6f}")


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    with TemporaryDirectory() as tmp:
        path = Path(tmp)/"mixed-tip.step"
        build().exportStep(str(path))
        check(Part.read(str(path)))
        if args.output:
            with args.output.open("xb") as output:
                output.write(path.read_bytes())
