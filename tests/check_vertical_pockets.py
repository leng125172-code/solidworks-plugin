"""Generate (--write) or verify the two-face vertical pocket fixture in FreeCAD."""
import argparse
from itertools import product
from pathlib import Path
import re
from tempfile import TemporaryDirectory

from check_reference_solids import Part, V, cylinders, near, require, section

FIXTURE = Path(__file__).resolve().parent / "fixtures" / "vertical-pockets.step"


def verify(path):
    shape = Part.read(str(path))
    require(shape.isValid() and len(shape.Solids) == 1, "expected one valid solid")
    solid = shape.Solids[0]
    require(solid.isClosed() and len(solid.Faces) == len(shape.Faces) == 16,
            "unexpected face count or open solid")
    cylinders(solid, set())
    near("volume", solid.Volume, 67590)
    # The shared section tool covers Y=-50..50. Centre the 90 mm stock on a
    # copy so it sees both pockets. Preserve the STEP datum at (0,0,0).
    centered = solid.copy()
    centered.translate(V(0, -45, 0))
    contour = [(0, 0), (45, 0), (45, 9), (80, 9), (80, 0), (90, 0),
               (90, 16), (35, 16), (35, 4), (5, 4), (5, 16), (0, 16)]
    section(centered, "x", 23, 765, [(y - 45, z) for y, z in contour])
    stock = list(product((0, 60), (-45, 45)))
    section(centered, "z", 16, 4620, stock + list(product((7, 33), (-40, -10))), loops=2)
    section(centered, "z", 0, 4350, stock + list(product((13, 43), (0, 35))), loops=2)
    for y, xlim, z, normal, web, area in [
        (20, (7, 33), 4, 1, 4, 780), (60, (13, 43), 9, -1, 7, 1050)
    ]:
        floors = [f for f in solid.Faces if abs(f.BoundBox.ZMin - z) < 1e-6
                  and abs(f.BoundBox.ZMax - z) < 1e-6]
        require(len(floors) == 1, "missing or split floor")
        face = floors[0]
        near("floor area", face.Area, area)
        near("floor normal", face.normalAt(0, 0).z, normal)
        near("web", face.BoundBox.ZMin if normal > 0 else 16 - face.BoundBox.ZMax, web)
        mouth = 16 if normal > 0 else 0
        section(solid, "y", y, 960 - (xlim[1] - xlim[0]) * (16 - web),
                list(product((0, 60), (0, 16))) + list(product(xlim, (mouth, z))))
    section(solid, "y", 40, 960, list(product((0, 60), (0, 16))))


def make(lower_front=True, upper_front=False, upper_x=13, lower_y=5):
    stock = Part.makeBox(60, 90, 16)
    for x, y, length, width, web, front in [
        (7, lower_y, 26, 30, 4, lower_front), (upper_x, 45, 30, 35, 7, upper_front)
    ]:
        tool = Part.makeBox(length, width, 17 - web, V(x, y, web if front else -1))
        stock = stock.cut(tool)
    return stock.removeSplitter()


def write():
    FIXTURE.parent.mkdir(exist_ok=True)
    with TemporaryDirectory(dir=FIXTURE.parent) as tmp:
        path = Path(tmp) / FIXTURE.name
        make().exportStep(str(path))
        data = re.sub(rb"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d",
                      b"2000-01-01T00:00:00", path.read_bytes(), count=1)
        path.write_bytes(data)
        verify(path)
        path.replace(FIXTURE)


def reject_wrong_cuts():
    # The X-shift even preserves the complete X=23 section contour.
    with TemporaryDirectory() as tmp:
        for name, options in [
            ("both-front", dict(upper_front=True)),
            ("both-back", dict(lower_front=False)),
            ("reversed", dict(lower_front=False, upper_front=True)),
            ("shift-x", dict(upper_x=17)),
            ("shift-y", dict(lower_y=8)),
        ]:
            path = Path(tmp) / (name + ".step")
            wrong = make(**options)
            near(name, wrong.Volume, 67590)
            wrong.exportStep(str(path))
            try:
                verify(path)
            except ValueError:
                continue
            raise ValueError("accepted " + name)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true", help="regenerate the fixture")
    if parser.parse_args().write:
        write()
    verify(FIXTURE)
    reject_wrong_cuts()
    print("PASS lower +Z depth 12 web 4, upper -Z depth 9 web 7, volume 67590 mm3, X=23 section 765 mm2")
