"""STEP round trip for a pocket, a front three-stage bore and a rear through taper."""
from argparse import ArgumentParser
from math import isclose, pi
from pathlib import Path
from tempfile import TemporaryDirectory
import FreeCAD
import Part

V = FreeCAD.Vector


def build():
    stock = Part.makeBox(100, 160, 20)
    pocket = Part.makeBox(40, 20, 10, V(30, 10, 10))
    plate = stock.cut(pocket)
    for radius, depth in [(8, 4), (6, 10), (4, 20)]:
        plate = plate.cut(Part.makeCylinder(radius, depth, V(50, 75, 20), V(0, 0, -1)))
    return plate.cut(Part.makeCone(6, 4, 20, V(50, 125, 0)))


def check(solid):
    # Non-overlapping cylinders and a single conical frustum.
    expected = 312000 - pi*(64*4 + 36*6 + 16*10 + 20*(36 + 24 + 16)/3)
    if not solid.isValid() or len(solid.Solids) != 1 or not isclose(
            solid.Volume, expected, abs_tol=1e-5):
        raise ValueError("mixed steps stock")
    section = solid.common(Part.makePlane(180, 40, V(50, -10, -10), V(1, 0, 0), V(0, 1, 0)))
    faces = sorted(section.Faces, key=lambda face: face.CenterOfMass.y)
    if len(faces) != 3 or not isclose(section.Area, 2584, abs_tol=1e-5):
        raise ValueError("mixed steps section")
    for i, (face, area) in enumerate(zip(faces, (1192, 792, 600))):
        if len(face.Wires) != 1 or not isclose(face.Area, area, abs_tol=1e-5):
            raise ValueError(f"wrong material island {i}")

    def vertex(y, z):
        if not any((v.Point - V(50, y, z)).Length < 1e-5 for v in section.Vertexes):
            raise ValueError(f"missing section vertex at {y}, {z}")

    for y in (10, 30):
        vertex(y, 10)
        vertex(y, 20)
    for sign in (-1, 1):
        for radius, low, high in [(8, 16, 20), (6, 10, 16), (4, 0, 10)]:
            vertex(75 + sign*radius, low)
            vertex(75 + sign*radius, high)
        vertex(125 + sign*6, 0)
        vertex(125 + sign*4, 20)
    # Probe both sides of the nominal wall, including interior points on the taper.
    for y, samples in [(75, [(18, 8), (13, 6), (5, 4)]),
                       (125, [(1, 5.9), (10, 5), (19, 4.1)])]:
        for z, radius in samples:
            if (solid.isInside(V(50 + radius - 0.05, y, z), 1e-6, False) or
                    not solid.isInside(V(50 + radius + 0.05, y, z), 1e-6, False)):
                raise ValueError(f"wrong wall at Y={y}, Z={z}")
    print(f"PASS mixed steps STEP volume {solid.Volume:.6f}, axial area {section.Area:.6f}, "
          f"islands {', '.join(f'{f.Area:.6f}' for f in faces)}")


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    with TemporaryDirectory() as tmp:
        path = Path(tmp)/"mixed-steps.step"
        build().exportStep(str(path))
        check(Part.read(str(path)))
        if args.output:
            with args.output.open("xb") as output:
                output.write(path.read_bytes())
