"""Generate (--write) or verify the X14 rear pocket with FreeCAD, in mm."""
import argparse
from pathlib import Path
import re
from tempfile import TemporaryDirectory

from check_reference_solids import Part, V, cylinders, near, require, section

FIXTURE = Path(__file__).resolve().parent / "fixtures" / "rear-pocket.step"


def verify(path):
    shape = Part.read(str(path))
    require(shape.isValid() and len(shape.Solids) == 1, "expected one solid")
    solid = shape.Solids[0]
    require(solid.isClosed() and len(solid.Faces) == len(shape.Faces) == 11,
            "unexpected face count or open solid")
    cylinders(solid, set())
    near("volume", solid.Volume, 32640)
    section(solid, "y", 0, 656, [(0, 0), (9, 0), (9, 10), (49, 10),
                                 (49, 0), (66, 0), (66, 16), (0, 16)])
    stock = [(0, -20), (66, -20), (66, 20), (0, 20)]
    rim = [(9, -12), (49, -12), (49, 12), (9, 12)]
    section(solid, "z", 0, 1680, stock + rim, loops=2)
    section(solid, "z", 16, 2640, stock)
    floors = [f for f in solid.Faces if abs(f.BoundBox.ZMin - 10) < 1e-6
              and abs(f.BoundBox.ZMax - 10) < 1e-6]
    require(len(floors) == 1, "missing or split floor")
    near("floor area", floors[0].Area, 960)
    near("floor normal", floors[0].normalAt(0, 0).z, -1)


def write():
    stock = Part.makeBox(66, 40, 16, V(0, -20, 0))
    tool = Part.makeBox(40, 24, 11, V(9, -12, -1))
    FIXTURE.parent.mkdir(exist_ok=True)
    with TemporaryDirectory(dir=FIXTURE.parent) as tmp:
        path = Path(tmp) / FIXTURE.name
        stock.cut(tool).removeSplitter().exportStep(str(path))
        # Freeze only the export timestamp for repeatable fixture generation.
        data = re.sub(rb"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d",
                      b"2000-01-01T00:00:00", path.read_bytes(), count=1)
        path.write_bytes(data)
        verify(path)
        path.replace(FIXTURE)


def reject_wrong_cuts():
    stock = Part.makeBox(66, 40, 16, V(0, -20, 0))
    with TemporaryDirectory() as tmp:
        for name, x, z in [("front", 9, 6), ("swapped", 17, -1)]:
            path = Path(tmp) / (name + ".step")
            wrong = stock.cut(Part.makeBox(40, 24, 11, V(x, -12, z)))
            near(name, wrong.Volume, 32640)
            wrong.exportStep(str(path))
            try:
                verify(path)
            except ValueError:
                continue
            raise ValueError("accepted wrong pocket " + name)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true", help="regenerate the fixture")
    if parser.parse_args().write:
        write()
    verify(FIXTURE)
    reject_wrong_cuts()
    print("PASS X14 -Z opening, depth 10, web 6, volume 32640 mm3, Y=0 section 656 mm2")
