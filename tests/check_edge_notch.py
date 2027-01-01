"""TC-SLOT-03. Reopen four artificial STEP solids with seams in the U end."""
from math import cos, sin, pi, isclose
from pathlib import Path
from tempfile import TemporaryDirectory
import csv
import sys
import FreeCAD
import Part

V=FreeCAD.Vector
STOCK=(150,160,16)
SAMPLES=(('right',122,130,1,0),('left',28,125,-1,0),
         ('top',48,132,0,1),('bottom',67,28,0,-1))


def require(value,reason):
    if not value:
        raise ValueError(reason)


def build(path,center,exit_dir):
    normal=V(-exit_dir.y,exit_dir.x,0)
    def end(t):
        return center+normal*(5*cos(t))-exit_dir*(5*sin(t))
    # A very short segment adjacent to the extreme must not be chosen
    # solely because its midpoint happens to be closer to the far tangent.
    angles=(0,1.54,1.56,pi)
    edges=[Part.Arc(end(a),end((a+b)/2),end(b)).toShape() for a,b in zip(angles,angles[1:])]
    mouth=center+exit_dir*30
    pts=[end(pi),mouth-normal*5,mouth+normal*5,end(0)]
    edges.extend(Part.makeLine(p,q) for p,q in zip(pts,pts[1:]))
    cut=Part.Face(Part.Wire(edges)).extrude(V(0,0,16))
    Part.makeBox(*STOCK).cut(cut).exportStep(str(path))


def read(path):
    shape=Part.read(str(path))
    cut=Part.makeBox(*STOCK).cut(shape)
    for solid in (shape,cut):
        require(solid.isValid() and len(solid.Solids)==1 and solid.Solids[0].isClosed(),'invalid solid')
    require(isclose(cut.Volume,(280+12.5*pi)*16,abs_tol=1e-5),'removed volume')
    rows=[]
    for face in cut.Faces:
        if not isinstance(face.Surface,Part.Cylinder):
            continue
        require(isclose(face.Surface.Radius,5,abs_tol=1e-7),'radius')
        pair=[]
        for edge in face.Edges:
            if not isinstance(edge.Curve,Part.Circle):
                continue
            lo,hi=edge.ParameterRange
            a,m,b=(edge.valueAt(t) for t in (lo,(lo+hi)/2,hi))
            require(abs(a.z-b.z)+abs(a.z-m.z)<1e-6,'tilted edge')
            c=edge.Curve.Center
            pair.append((a.z,a.x,a.y,b.x,b.y,m.x,m.y,c.x,c.y,face.Area))
        pair.sort()
        require(len(pair)==2 and abs(pair[0][0])+abs(pair[1][0]-16)<1e-6,'rim levels')
        rows.append(pair)
    require(len(rows)==3 and isclose(sum(pair[0][-1] for pair in rows),80*pi,abs_tol=1e-6),'split wall areas')
    return sorted(rows)


if __name__=='__main__':
    writer=csv.writer(sys.stdout,lineterminator='\n')
    writer.writerow('side wall z x1 y1 x2 y2 xm ym cx cy area'.split())
    with TemporaryDirectory() as folder:
        for side,x,y,dx,dy in SAMPLES:
            path=Path(folder)/(side+'.step')
            build(path,V(x,y,0),V(dx,dy,0))
            for i,pair in enumerate(read(path)):
                for row in pair:
                    writer.writerow([side,i]+[round(n,8) or 0 for n in row])
