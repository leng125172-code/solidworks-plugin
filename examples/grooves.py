"""Nine independent synthetic solids and actual section outlines from STEP."""
from pathlib import Path
import json
from math import sqrt,asin,pi
import FreeCAD as App
import Part
import TechDraw
V=App.Vector
root=Path(__file__).parent
folder=root/'grooves'
folder.mkdir(exist_ok=True)
def box(x,y,z,l,w,h):return Part.makeBox(l,w,h,V(x,y,z))
def cyl(x,r,l):return Part.makeCylinder(r,l,V(x,0,0),V(1,0,0))
def stadium(a,b,r,h):
    tool=box(a,-r,h,b-a,2*r,24)
    for x in (a,b):tool=tool.fuse(Part.makeCylinder(r,24,V(x,0,h)))
    return tool.removeSplitter()

base=box(0,-20,0,66,40,16)
shaft=cyl(0,16,66)
def ring(x,w,r):return cyl(x,22,w).cut(cyl(x,r,w))
seat=Part.makeCylinder(31,12).cut(Part.makeCylinder(12,12))
seal=Part.makeCylinder(24,4,V(0,0,9)).cut(Part.makeCylinder(20,4,V(0,0,9)))
d=6+8/sqrt(3)
tool=Part.Face(Part.makePolygon([V(-1,y,z) for y,z in [(-6,16),(6,16),(d,8),(-d,8),(-6,16)]])).extrude(V(68,0,0))
pocket=box(13,-12,6,40,24,11)
for x in [13,53]:
    for y in [-12,12]:pocket=pocket.fuse(Part.makeCylinder(3,11,V(x,y,6)))
oil=shaft
for x in [12,25,38,51]:oil=oil.cut(ring(x,3,14.5))
items=[
 ('straight',base.cut(stadium(13,53,5,10)),'end'),
 ('tee',base.cut(box(-1,-5,10,68,10,7)).cut(box(-1,-10,5,68,20,5)),'end'),
 ('dovetail',base.cut(tool),'end'),
 ('key',shaft.cut(stadium(15,51,4,12)),'end'),
 ('clip',shaft.cut(ring(56,2,14.5)),'axial'),
 ('seal',seat.cut(seal),'radial'),
 ('relief',cyl(0,20,20).fuse(cyl(20,14,46)).cut(ring(20,4,12)),'axial'),
 ('oil',oil,'axial'),
 ('corner',base.cut(pocket),'plan')]
# Additional controls for edge treatments, channels and solid features.
def chamfer(a,b):
    tool=Part.Face(Part.makePolygon([V(-1,y,z) for y,z in
        [(-20,16-b),(-20+a,16),(-20,16),(-20,16-b)]])).extrude(V(68,0,0))
    return base.cut(tool)
def round_edge(s,y,z,r):
    edges=[e for e in s.Edges if e.BoundBox.XLength>65 and
           abs(e.CenterOfMass.y-y)<1e-6 and abs(e.CenterOfMass.z-z)<1e-6]
    assert len(edges)==1
    return s.makeFillet(r,edges)
raised=base.fuse(box(0,0,16,66,20,12))
deep=base.cut(Part.makeCylinder(2,68,V(-1,0,8),V(1,0,0)))
cross=deep.cut(Part.makeCylinder(3,42,V(33,-21,8),V(0,1,0)))
light=base
for x in [5,35]:light=light.cut(box(x,-15,4,26,30,13))
items.extend([
 ('equal',chamfer(3,3),'end'),
 ('unequal',chamfer(6,3),'end'),
 ('outside',round_edge(base,-20,16,6),'end'),
 ('inside',round_edge(raised,0,16,5),'end'),
 ('deep',deep,'axial'),
 ('cross',cross,'channel'),
 ('step',raised,'end'),
 ('boss',base.fuse(Part.makeCylinder(12,12,V(33,0,16))),'end'),
 ('pocket',base.cut(box(13,-12,6,40,24,11)),'end'),
 ('light',light,'axial'),
 ('rib',base.fuse(box(0,-2,16,66,4,14)),'end'),
 ('wall',base.cut(box(2,-18,2,62,36,16)),'end')])
data=[]
for name,part,orient in items:
    path=str(folder/(name+'.step'))
    part=part.removeSplitter()
    part.exportStep(path)
    s=Part.read(path)
    print(name,len(s.Solids),s.isValid(),s.Volume-part.Volume)
    assert len(s.Solids)==1 and s.isValid() and abs(s.Volume-part.Volume)<part.Volume*1e-6
    if orient=='end':
        plane=Part.makePlane(120,120,V(33,-60,-60),V(1,0,0),V(0,1,0))
        project=lambda p:(p.y,p.z)
    elif orient in ('plan','channel'):
        plane=Part.makePlane(120,120,V(-10,-60,11 if orient=="plan" else 8))
        project=lambda p:(p.x,p.y)
    else:
        plane=Part.makePlane(120,120,V(-40,0,-60),V(0,-1,0),V(1,0,0))
        project=lambda p:(p.x,p.z)
    sliced=s.common(plane)
    areas=dict(straight=580,tee=480,dovetail=640-8*(6+d),key=256*pi-4*sqrt(240)-256*asin(.25)+96,clip=66*32-2*3,seal=38*12-2*4*3,relief=20*40+46*28-4*4,oil=66*32-4*3*3,corner=66*40-40*24-27*pi)
    areas.update(equal=635.5,unequal=631,outside=640-36+9*pi,inside=880+25-25*pi/4,
        deep=66*12,cross=60*36,step=880,boss=640+24*12,pocket=640-24*10,
        light=66*16-2*26*12,rib=696,wall=640-36*14)
    assert abs(sliced.Area-areas[name])<1e-4,(name,sliced.Area,areas[name])
    contours=[]
    for w in sliced.Wires:
        pts=w.discretize(Deflection=.01)
        contours.append([project(p) for p in pts])
    strokes=[[i>=5,[(p.x,p.y) for p in e.discretize(Deflection=.01)]]
             for i,group in enumerate(TechDraw.projectEx(s,V(1,-1,1))) if i in (0,1,3,5,6,8) for e in group.Edges]
    data.append(dict(name=name,area=sliced.Area,section=contours,iso=strokes))
    print(name,round(sliced.Area,4))
(root/'grooves.json').write_text(json.dumps(data))
