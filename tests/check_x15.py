"""Build a translated X15 plate, then independently check STEP geometry in FreeCAD."""
from argparse import ArgumentParser
from math import isclose, pi
from pathlib import Path
from tempfile import TemporaryDirectory
import FreeCAD
import Part

V = FreeCAD.Vector


def build():
    billet = Part.makeBox(120, 80, 16, V(-40, -40, -8))
    window = Part.makeBox(35, 20, 20, V(-30, -30, -10))
    slot = Part.makeBox(30, 10, 20, V(25, -25, -10))
    for x in (25, 55):
        slot = slot.fuse(Part.makeCylinder(5, 20, V(x, -20, -10)))
    plate = billet.cut(window).cut(slot.removeSplitter())
    for x, diameter in [(-20, 6), (0, 5), (20, 6.6), (40, 6.6), (60, 8)]:
        plate = plate.cut(Part.makeCylinder(diameter/2, 20, V(x, 10, -10)))
    for x, bottom in [(20, 1.2), (40, -8)]:
        plate = plate.cut(Part.makeCylinder(5.5, 6.8, V(x, 10, bottom)))
    return plate


def check(solid):
    if not solid.isValid() or len(solid.Solids) != 1:
        raise ValueError("X15 stock")
    removed = 16*(700+300+25*pi) + pi/4*(16*(36+25+2*6.6**2+64)+2*6.8*(121-6.6**2))
    if not isclose(solid.Volume, 120*80*16-removed, abs_tol=1e-5):
        raise ValueError("X15 volume")
    section = solid.common(Part.makePlane(140, 40, V(-50,10,-20), V(0,-1,0), V(1,0,0)))
    if len(section.Faces)!=6 or not isclose(section.Area,1344.96,abs_tol=1e-5):
        raise ValueError("X15 axial section")
    for x,z in [(20,1.2),(40,-1.2)]:
        for dx in (-5.5,-3.3,3.3,5.5):
            if not any((vertex.Point-V(x+dx,10,z)).Length<1e-5 for vertex in section.Vertexes):
                raise ValueError("X15 inverted or missing shoulder")
    print(f"PASS X15 STEP volume {solid.Volume:.6f}, axial area {section.Area:.6f}, six islands")


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, help="Keep a new STEP copy after validation")
    args = parser.parse_args()
    with TemporaryDirectory() as tmp:
        path = Path(tmp)/"X15.step"
        build().exportStep(str(path))
        check(Part.read(str(path)))
        if args.output:
            with args.output.open("xb") as output:
                output.write(path.read_bytes())
