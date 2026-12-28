"""Round-trip a pocket and two through pilots with opposing countersinks through STEP."""
from argparse import ArgumentParser
from math import isclose, pi, radians, sqrt, tan
from pathlib import Path
from tempfile import TemporaryDirectory
import FreeCAD
import Part

V = FreeCAD.Vector


def build():
    stock = Part.makeBox(100, 120, 16)
    pocket = Part.makeBox(40, 20, 10, V(30, 10, 6))
    plate = stock.cut(pocket)
    for y, entry, direction, radius, angle in [(60, 16, -1, 6, 90), (90, 0, 1, 7, 120)]:
        axis = V(0, 0, direction)
        start = V(50, y, entry)
        depth = (radius - 3) / tan(radians(angle / 2))
        cone = Part.makeCone(radius, 3, depth, start, axis)
        pilot = Part.makeCylinder(3, 16 - depth, start + axis * depth, axis)
        plate = plate.cut(cone.fuse(pilot))
    return plate


def check(solid):
    rear_depth = 4 / sqrt(3)
    # Two full pilots plus only the extra annular volume of each frustum.
    expected = 184000 - pi * (2*9*16 + 36 + 52*rear_depth/3)
    if not solid.isValid() or len(solid.Solids) != 1 or not isclose(
            solid.Volume, expected, abs_tol=1e-5):
        raise ValueError("mixed countersink stock")
    section = solid.common(Part.makePlane(140, 40, V(50, -10, -10), V(1, 0, 0), V(0, 1, 0)))
    faces = sorted(section.Faces, key=lambda face: face.CenterOfMass.y)
    # Each flared opening removes one triangle from either neighboring island.
    areas = [57*16 - 200 - 4.5, 24*16 - 4.5 - 2*rear_depth, 27*16 - 2*rear_depth]
    if len(faces) != 3 or not isclose(section.Area, 1519 - 4*rear_depth, abs_tol=1e-5):
        raise ValueError("mixed countersink section")
    for i, (face, area) in enumerate(zip(faces, areas)):
        if len(face.Wires) != 1 or not isclose(face.Area, area, abs_tol=1e-5):
            raise ValueError(f"wrong material island {i}")

    def vertex(y, z):
        if not any((v.Point - V(50, y, z)).Length < 1e-5 for v in section.Vertexes):
            raise ValueError(f"missing section vertex at {y}, {z}")

    for y in (10, 30):
        vertex(y, 6)
        vertex(y, 16)
    for sign in (-1, 1):
        vertex(60 + sign*6, 16)
        vertex(60 + sign*3, 13)
        vertex(60 + sign*3, 0)
        vertex(90 + sign*7, 0)
        vertex(90 + sign*3, rear_depth)
        vertex(90 + sign*3, 16)
    # At radius 4 the mouth is open, while the opposite end is solid.
    for y, mouth, exit_z in [(60, 15.9, 0.1), (90, 0.1, 15.9)]:
        if (solid.isInside(V(54, y, mouth), 1e-6, False) or
                not solid.isInside(V(54, y, exit_z), 1e-6, False) or
                solid.isInside(V(50, y, exit_z), 1e-6, False)):
            raise ValueError(f"wrong countersink direction or blocked pilot at Y={y}")
    print(f"PASS mixed sink STEP volume {solid.Volume:.6f}, axial area {section.Area:.6f}, "
          f"islands {', '.join(f'{f.Area:.6f}' for f in faces)}")


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    with TemporaryDirectory() as tmp:
        path = Path(tmp)/"mixed-sink.step"
        build().exportStep(str(path))
        check(Part.read(str(path)))
        if args.output:
            with args.output.open("xb") as output:
                output.write(path.read_bytes())
