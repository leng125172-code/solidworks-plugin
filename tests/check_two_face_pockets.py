"""Generate (--write) or verify an opposed-face pair of offset blind pockets in mm."""
import argparse
from itertools import product
from pathlib import Path
import re
from tempfile import TemporaryDirectory

from check_reference_solids import Part, V, cylinders, near, require, section

FIXTURE = Path(__file__).resolve().parent / "fixtures" / "two-face-pockets.step"


def verify(path):
    shape = Part.read(str(path))
    require(shape.isValid() and len(shape.Solids) == 1, "expected one valid solid")
    solid = shape.Solids[0]
    require(solid.isClosed() and len(solid.Faces) == len(shape.Faces) == 16,
            "unexpected face count or open solid")
    cylinders(solid, set())
    near("volume", solid.Volume, 25860)
    section(solid, "y", 0, 510, [(0, 0), (35, 0), (35, 9), (61, 9),
                                 (61, 0), (66, 0), (66, 16), (31, 16),
                                 (31, 4), (5, 4), (5, 16), (0, 16)])
    stock = list(product((0, 66), (-20, 20)))
    section(solid, "z", 16, 1860, stock + list(product((5, 31), (-15, 15))), loops=2)
    section(solid, "z", 0, 1860, stock + list(product((35, 61), (-15, 15))), loops=2)
    for x, z, normal, web in [(5, 4, 1, 4), (35, 9, -1, 7)]:
        floor = [f for f in solid.Faces if abs(f.BoundBox.ZMin - z) < 1e-6
                 and abs(f.BoundBox.ZMax - z) < 1e-6]
        require(len(floor) == 1, "missing or split floor")
        face = floor[0]
        near("floor X", face.BoundBox.XMin, x)
        near("floor area", face.Area, 780)
        near("floor normal", face.normalAt(0, 0).z, normal)
        near("web", face.BoundBox.ZMin if normal > 0 else 16 - face.BoundBox.ZMax, web)
        mouth = 16 if normal > 0 else 0
        section(solid, "x", x + 13, 160 + 30 * web,
                list(product((-20, 20), (0, 16))) + list(product((-15, 15), (mouth, z))))
    section(solid, "x", 33, 640, list(product((-20, 20), (0, 16))))


def make(left, right):
    stock = Part.makeBox(66, 40, 16, V(0, -20, 0))
    for x, (front, web) in [(5, left), (35, right)]:
        tool = Part.makeBox(26, 30, 17 - web, V(x, -15, web if front else -1))
        stock = stock.cut(tool)
    return stock.removeSplitter()


def write():
    FIXTURE.parent.mkdir(exist_ok=True)
    with TemporaryDirectory(dir=FIXTURE.parent) as tmp:
        path = Path(tmp) / FIXTURE.name
        make((True, 4), (False, 7)).exportStep(str(path))
        data = re.sub(rb"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d",
                      b"2000-01-01T00:00:00", path.read_bytes(), count=1)
        path.write_bytes(data)
        verify(path)
        path.replace(FIXTURE)


def reject_wrong_cuts():
    # Neither total volume nor the common section area distinguishes these.
    with TemporaryDirectory() as tmp:
        for name, left, right in [
            ("both-front", (True, 4), (True, 7)),
            ("both-back", (False, 4), (False, 7)),
            ("reversed", (False, 4), (True, 7)),
            ("swapped-webs", (True, 7), (False, 4)),
        ]:
            path = Path(tmp) / (name + ".step")
            wrong = make(left, right)
            near(name, wrong.Volume, 25860)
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
    print("PASS +Z left depth 12 web 4, -Z right depth 9 web 7, volume 25860 mm3, Y=0 section 510 mm2")
