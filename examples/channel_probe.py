"""Extract P05/P06 channel mouths from STEP and independent in-memory controls.

Run with FreeCAD's Python. All coordinates are in mm. Only the expected outcome
is supplied by the fixture, never the measured dimensions or number of mouths.
"""
import csv
import argparse
import io
from math import pi
from pathlib import Path

import FreeCAD
import Part

ROOT = Path(__file__).resolve().parent
V = FreeCAD.Vector
AXES = "XYZ"
TOL = 1e-6


def plate():
    return Part.makeBox(66, 40, 16, V(0, -20, 0))


def controls():
    for name, expected in (("deep", "single"), ("cross", "cross")):
        yield name, expected, Part.read(str(ROOT / "grooves" / (name + ".step")))

    # Changing only the planes of these two bores separates the four cases
    # of no contact, tangency, eccentric overlap and a shared centerline point.
    def pair(zx, zy, radius=3, length=42):
        x = Part.makeCylinder(2, 68, V(-1, 0, zx), V(1, 0, 0))
        y = Part.makeCylinder(radius, length, V(33, -21, zy), V(0, 1, 0))
        return plate().cut(x).cut(y)

    yield "separate", "reject", pair(5, 11)
    yield "tangent", "reject", pair(5, 10)
    yield "offset", "reject", pair(8, 9.5)
    yield "equal", "cross", pair(8, 8, radius=2)
    yield "blind", "reject", pair(8, 8, length=30)

    rev = plate().cut(Part.makeCylinder(2, 68, V(67, 0, 8), V(-1, 0, 0)))
    rev = rev.cut(Part.makeCylinder(3, 42, V(33, 21, 8), V(0, -1, 0)))
    rev.translate(V(-91.25, 36.5, -19.75))
    yield "reversed", "cross", rev

    z = Part.makeCylinder(3, 18, V(33, 0, -1), V(0, 0, 1))
    yield "xz", "cross", plate().cut(Part.makeCylinder(2, 68, V(-1, 0, 8), V(1, 0, 0))).cut(z)
    yield "yz", "cross", plate().cut(Part.makeCylinder(2, 42, V(33, -21, 8), V(0, 1, 0))).cut(z)


def extract(shape):
    if len(shape.Solids) != 1 or not shape.isValid() or not shape.Solids[0].isClosed():
        raise ValueError("need a single valid closed solid")
    solid = shape.Solids[0]
    box = solid.BoundBox
    bounds = (box.XMin, box.YMin, box.ZMin, box.XMax, box.YMax, box.ZMax)
    planes, rims = set(), []
    for face in solid.Faces:
        if not isinstance(face.Surface, Part.Plane):
            continue
        normal = face.normalAt(0, 0)
        axis = max(range(3), key=lambda i: abs(normal[i]))
        side = axis if normal[axis] < 0 else axis + 3
        if abs(abs(normal[axis])-1) > 1e-10 or abs(face.CenterOfMass[axis]-bounds[side]) > TOL:
            continue  # In particular, the blind bottom is not a mouth.
        if side in planes:
            raise ValueError("split exterior plane")
        planes.add(side)
        for wire in face.Wires:
            if wire.isSame(face.OuterWire):
                continue
            if len(wire.Edges) != 1 or not wire.isClosed():
                raise ValueError("split or open exterior wire")
            edge = wire.Edges[0]
            curve = edge.Curve
            if (not isinstance(curve, Part.Circle) or not edge.isClosed()
                    or abs(edge.Length-2*pi*curve.Radius) > TOL
                    or abs(abs(curve.Axis[axis])-1) > 1e-10
                    or abs(curve.Center[axis]-bounds[side]) > TOL):
                raise ValueError("invalid circular rim")
            rims.append((AXES[axis], *curve.Center, 2*curve.Radius))
    if len(planes) != 6 or not rims:
        raise ValueError("missing exterior face or channel opening")
    return (*bounds, solid.Volume), sorted(rims)


def measure_section(shape, body, mouths):
    # Independent boolean cut of the actual solid at the sample datum.
    # No C# predicted contours are used to generate this reference.
    axes = sorted({AXES.index(item[0]) for item in mouths})
    u, v = axes if len(axes) == 2 else (0, 2)
    n = 3-u-v
    origin = [body[i]-1 for i in range(3)]
    origin[n] = (body[n]+body[n+3])/2
    vec = lambda k: V(*(int(i==k) for i in range(3)))
    plane = Part.makePlane(body[u+3]-body[u]+2, body[v+3]-body[v]+2,
                           V(*origin), vec(u).cross(vec(v)), vec(u))
    cut = shape.common(plane)
    regions = []
    for face in cut.Faces:
        box = face.BoundBox
        lower = (box.XMin,box.YMin,box.ZMin)
        upper = (box.XMax,box.YMax,box.ZMax)
        if abs(face.Area-(upper[u]-lower[u])*(upper[v]-lower[v]))>TOL:
            raise ValueError("nonrectangular material region")
        regions.append((AXES[u]+AXES[v], origin[n]-body[n],
                        lower[u]-body[u], lower[v]-body[v],
                        upper[u]-body[u], upper[v]-body[v], face.Area))
    if len(regions) != (2 if len(axes)==1 else 4):
        raise ValueError("unexpected channel section topology")
    return sorted(regions)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true", help="compare only, never overwrite reference CSV")
    args = parser.parse_args()
    rows, sections = [], []
    for name, expected, shape in controls():
        try:
            body, mouths = extract(shape)
        except ValueError as exc:
            raise ValueError(f"{name}: {exc}") from exc
        if expected != "reject":
            sections.extend((name,*region) for region in measure_section(shape,body,mouths))
        for mouth in mouths:
            rows.append((name, expected, *body, *mouth))
    for name, header, data in [
        ("channel-profiles.csv","case,expected,x0,y0,z0,x1,y1,z1,volume,axis,x,y,z,d",rows),
        ("channel-sections.csv","case,uv,offset,u0,v0,u1,v1,area",sections),
    ]:
        buf = io.StringIO()
        writer = csv.writer(buf, lineterminator="\n")
        writer.writerow(header.split(","))
        writer.writerows(data)
        path = ROOT / name
        if args.check:
            if path.read_bytes() != buf.getvalue().encode("ascii"):
                raise ValueError(f"{name} changed; inspect STEP, kernel and export versions")
        else:
            path.write_bytes(buf.getvalue().encode("ascii"))
    print(f"PASS: {len({r[0] for r in rows})} channel solids, {len(rows)} measured exterior mouths, {len(sections)} regions")


if __name__ == "__main__":
    main()
