"""Round-trip a pocket and opposing blind drills with 90 degree conical shoulders."""
from argparse import ArgumentParser
from math import isclose, pi, radians, tan
from pathlib import Path
from tempfile import TemporaryDirectory
import FreeCAD
import Part

V = FreeCAD.Vector
TIP = 4 / tan(radians(118 / 2))


def build():
    stock = Part.makeBox(100, 160, 20)
    pocket = Part.makeBox(40, 20, 10, V(30, 10, 10))
    plate = stock.cut(pocket)
    for y, entry, direction in [(75, 20, -1), (125, 0, 1)]:
        axis = V(0, 0, direction)
        start = V(50, y, entry)
        shoulder = (7 - 4) / tan(radians(90 / 2))
        neck = 4 + shoulder
        mouth = Part.makeCylinder(7, 4, start, axis)
        taper = Part.makeCone(7, 4, shoulder, start + axis * 4, axis)
        pilot = Part.makeCylinder(4, 14 - neck, start + axis * neck, axis)
        tip = Part.makeCone(4, 0, TIP, start + axis * 14, axis)
        plate = plate.cut(mouth.fuse(taper).fuse(pilot).fuse(tip))
    return plate


def check(solid):
    # Coefficients of pi for the mouth, frustum, pilot and tip of one hole.
    expected = 312000 - 2*pi*(196 + 93 + 112 + 16*TIP/3)
    if not solid.isValid() or len(solid.Solids) != 1 or not isclose(
            solid.Volume, expected, abs_tol=1e-5):
        raise ValueError("mixed shoulder stock")
    section = solid.common(Part.makePlane(180, 40, V(50, -10, -10), V(1, 0, 0), V(0, 1, 0)))
    area = 3000 - 2*(56 + 33 + 56 + 4*TIP)
    if len(section.Faces) != 1 or len(section.Wires) != 1 or not isclose(
            section.Area, area, abs_tol=1e-5):
        raise ValueError("mixed shoulder section")

    def vertex(y, z):
        for v in section.Vertexes:
            if (v.Point - V(50, y, z)).Length < 1e-5:
                return v.Point
        raise ValueError(f"missing section vertex at {y}, {z}")

    for y in (10, 30):
        vertex(y, 10)
        vertex(y, 20)
    for sign in (-1, 1):
        for radius, front_z, rear_z in [(7, 20, 0), (7, 16, 4), (4, 13, 7), (4, 6, 14)]:
            vertex(75 + sign*radius, front_z)
            vertex(125 + sign*radius, rear_z)
    front = vertex(75, 6 - TIP)
    rear = vertex(125, 14 + TIP)
    for apex, direction in [(front, -1), (rear, 1)]:
        # At radius 5.5 the 90 degree shoulder crosses depth 5.5 from the entry.
        for point in (apex, V(55.5, apex.y, 14.5 if direction < 0 else 5.5)):
            delta = V(0, 0, direction * 0.1)
            if solid.isInside(point - delta, 1e-6, False) or not solid.isInside(point + delta, 1e-6, False):
                raise ValueError(f"wrong shoulder or tip direction at Y={apex.y}")
    print(f"PASS mixed shoulder STEP volume {solid.Volume:.6f}, axial area {section.Area:.6f}, "
          f"one island, front Z={front.z:.6f}, rear Z={rear.z:.6f}")


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    with TemporaryDirectory() as tmp:
        path = Path(tmp)/"mixed-shoulder.step"
        build().exportStep(str(path))
        check(Part.read(str(path)))
        if args.output:
            with args.output.open("xb") as output:
                output.write(path.read_bytes())
