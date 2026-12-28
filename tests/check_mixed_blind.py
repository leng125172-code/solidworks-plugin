"""Independent STEP round trip for the MixedBlindCases axial section."""
from argparse import ArgumentParser
from math import isclose, pi
from pathlib import Path
from tempfile import TemporaryDirectory
import FreeCAD
import Part

V = FreeCAD.Vector


def build():
    stock = Part.makeBox(100, 120, 16)
    pocket = Part.makeBox(40, 20, 10, V(30, 10, 6))
    front = Part.makeCylinder(5, 5, V(50, 60, 11))
    rear = Part.makeCylinder(5, 8, V(50, 90, 0))
    return stock.cut(pocket).cut(front).cut(rear)


def check(solid):
    if not solid.isValid() or len(solid.Solids) != 1 or not isclose(
            solid.Volume, 184000 - 325*pi, abs_tol=1e-5):
        raise ValueError("mixed blind stock")
    section = solid.common(Part.makePlane(140, 40, V(50, -10, -10), V(1, 0, 0), V(0, 1, 0)))
    if len(section.Faces) != 1 or not isclose(section.Area, 1590, abs_tol=1e-5):
        raise ValueError("mixed blind section")
    for y, low, high in [(10, 6, 16), (30, 6, 16), (55, 11, 16),
                         (65, 11, 16), (85, 0, 8), (95, 0, 8)]:
        for z in (low, high):
            if not any((v.Point - V(50, y, z)).Length < 1e-5 for v in section.Vertexes):
                raise ValueError(f"missing section vertex at {y}, {z}")
    print(f"PASS mixed blind STEP volume {solid.Volume:.6f}, axial area {section.Area:.6f}, one island")


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    with TemporaryDirectory() as tmp:
        path = Path(tmp)/"mixed-blind.step"
        build().exportStep(str(path))
        check(Part.read(str(path)))
        if args.output:
            with args.output.open("xb") as output:
                output.write(path.read_bytes())
