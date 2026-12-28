"""Read P01–P12 STEP files with FreeCAD and measure them independently in mm.

These are reference solids, not evidence of SOLIDWORKS menu or drawing support.
The expected sections below are nominal dimensions, not cached projections.
"""
from itertools import product
from math import cos, dist, pi, sin, sqrt
from pathlib import Path
import sys

import FreeCAD
import Part

V = FreeCAD.Vector
ROOT = Path(__file__).resolve().parents[1] / "examples" / "grooves"
NAMES = ("equal", "unequal", "outside", "inside", "deep", "cross",
         "step", "boss", "pocket", "light", "rib", "wall")
BASE = 66 * 40 * 16


def require(ok, message):
    if not ok:
        raise ValueError(message)


def near(label, measured, expected, tolerance=1e-5):
    require(abs(measured - expected) <= tolerance, f"{label}: {measured} != {expected}")


def section(solid, axis, offset, area, points, loops=1):
    """Verify section area, closed contours and all breakpoints in local coordinates."""
    plane = {
        "x": (V(offset, -50, -50), V(1, 0, 0), V(0, 1, 0), "yz"),
        "y": (V(-10, offset, -50), V(0, -1, 0), V(1, 0, 0), "xz"),
        "z": (V(-10, -50, offset), V(0, 0, 1), V(1, 0, 0), "xy"),
    }[axis]
    cut = solid.common(Part.makePlane(100, 100, *plane[:3]))
    label = f"section {axis}={offset}"
    near(label + " area", cut.Area, area)
    require(len(cut.Wires) == loops and all(w.isClosed() for w in cut.Wires), label + " contours")
    actual = [tuple(getattr(v.Point, c) for c in plane[3]) for v in cut.Vertexes]
    for point in points:
        match = next((p for p in actual if dist(p, point) <= 1e-5), None)
        require(match is not None, f"{label} missing vertex {point}")
        actual.remove(match)
    require(not actual, f"{label} unexpected vertices {actual}")


def cylinders(solid, expected):
    """Use the actual analytic faces, ignoring seam splits and axis sign."""
    found = set()
    for face in solid.Faces:
        surface = face.Surface
        if isinstance(surface, Part.Plane):
            continue
        require(isinstance(surface, Part.Cylinder), "unexpected curved surface")
        axis = next((a for a in "xyz" if abs(abs(getattr(surface.Axis, a)) - 1) < 1e-10), None)
        require(axis, "tilted cylinder")
        center = [round(getattr(surface.Center, c), 6) for c in "xyz" if c != axis]
        found.add((axis, *center, round(surface.Radius, 6)))
    require(found == expected, f"cylinders {found} != {expected}")


def check(name):
    shape = Part.read(str(ROOT / (name + ".step")))
    require(len(shape.Solids) == 1 and shape.isValid(), "expected one valid solid")
    solid = shape.Solids[0]
    require(solid.isClosed() and len(solid.Faces) == len(shape.Faces), "open or extra geometry")
    height = {"step": 28, "inside": 28, "boss": 28, "rib": 30}.get(name, 16)
    bounds = solid.BoundBox
    for key, value in zip(("XMin", "XMax", "YMin", "YMax", "ZMin", "ZMax"), (0, 66, -20, 20, 0, height)):
        near(key, getattr(bounds, key), value)
    axes = set()
    corners = [(-20, 0), (20, 0)]
    if name in ("equal", "unequal", "outside"):
        run, rise = {"equal": (3, 3), "unequal": (6, 3), "outside": (6, 6)}[name]
        area = 640 - run * rise / 2
        if name == "outside":
            axes.add(("x", -14, 10, 6))
            area = 640 - 36 + 9 * pi
        section(solid, "x", 33, area, corners + [(-20, 16-rise), (-20+run, 16), (20, 16)])
        volume = 66 * area
    elif name in ("inside", "step"):
        arc = name == "inside"
        if arc:
            axes.add(("x", -5, 21, 5))
        transition = [(-5, 16), (0, 21)] if arc else [(0, 16)]
        area = 640 + 20*12 + (25 - 25*pi/4 if arc else 0)
        section(solid, "x", 33, area, corners + [(-20, 16), (0, 28), (20, 28)] + transition)
        volume = 66 * area
    elif name in ("deep", "cross"):
        axes.add(("x", 0, 8, 2))
        volume = BASE - pi * 2**2 * 66
        if name == "deep":
            section(solid, "y", 0, 66 * 12, product((0, 66), (0, 6, 10, 16)), 2)
        else:
            axes.add(("y", 33, 8, 3))
            section(solid, "z", 8, 60 * 36, product((0, 30, 36, 66), (-20, -2, 2, 20)), 4)
            section(solid, "x", 33, 40 * 10, product((-20, 20), (0, 5, 11, 16)), 2)
            # Add the intersecting volume back once. Integrate rectangular
            # slices at z = 8 + 2 sin(t) over both halves of the intersection.
            dt = pi / 2048
            overlap = sum(32*cos(t)**2*sqrt(9-4*sin(t)**2)*dt
                          for t in ((i+0.5)*dt for i in range(1024)))
            volume += overlap - pi * 3**2 * 40
    elif name in ("boss", "rib"):
        r = 12 if name == "boss" else 2
        if name == "boss":
            axes.add(("z", 33, 0, r))
            # A displaced cut must not be accepted as a diametral section.
            half_chord = sqrt(r*r - 6*6)
            for offset in (27, 39):
                section(solid, "x", offset, 640 + 2*half_chord*(height-16),
                        corners + [(-20, 16), (20, 16)]
                        + list(product((-half_chord, half_chord), (16, height))))
        section(solid, "x", 33, 640 + 2*r*(height-16), corners + [(-20, 16), (20, 16)]
                + list(product((-r, r), (16, height))))
        volume = BASE + (pi*r*r if name == "boss" else 66*4) * (height-16)
    else:
        edges, half_width, floor = {
            "pocket": ((13, 53), 12, 6),
            "light": ((5, 31, 35, 61), 15, 4),
            "wall": ((2, 64), 18, 2),
        }[name]
        length = sum(b-a for a, b in zip(edges[::2], edges[1::2]))
        footprint = length * 2 * half_width
        section(solid, "z", 8, 66*40 - footprint, list(product((0, 66), (-20, 20)))
                + list(product(edges, (-half_width, half_width))), 1 + len(edges)//2)
        section(solid, "y", 0, 66*16 - length*(16-floor), list(product((0, 66), (0, 16)))
                + list(product(edges, (floor, 16))))
        volume = BASE - footprint * (16-floor)
    cylinders(solid, axes)
    # Intersecting cylinders carry approximate STEP trim curves.
    near("volume", solid.Volume, volume, 0.005 if name == "cross" else 1e-4)


def main():
    failures = []
    for i, name in enumerate(NAMES, 1):
        try:
            check(name)
        except Exception as error:
            failures.append(f"P{i:02d} {name}.step: {error}")
    if failures:
        print("\n".join(failures), file=sys.stderr)
        return 1
    print("PASS P01-P12: 12 STEP reference solids, sections, dimensions and volumes")
    return 0


if __name__ == "__main__":
    sys.exit(main())
