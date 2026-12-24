"""Synthetic fixture and measured cross sections, run in FreeCAD Python."""
import json
from math import pi, sqrt
from pathlib import Path
import FreeCAD as App
import Part
import TechDraw

root=Path(__file__).parent
V=App.Vector
stock=Part.makeBox(150,160,16)
plate=stock
volume=plate.Volume

def cut(x,y,z,h,length,width,r,angle=0,open_end=False):
    global plate,volume
    block=Part.makeBox(length,width,h,V(-length/2,-width/2,z))
    # Round ends with two cylinders to avoid fillets at the limiting radius.
    if width==2*r:
        block=Part.makeBox(length-2*r,width,h,V(-length/2+r,-r,z))
        for sign in (-1,1):
            block=block.fuse(Part.makeCylinder(r,h,V(sign*(length/2-r),0,z)))
        block=block.removeSplitter()
    elif r:
        block=block.makeFillet(r,[e for e in block.Edges if e.BoundBox.ZLength>0])
    block.rotate(V(),V(0,0,1),angle)
    block.translate(V(x,y+40,0))
    plate=plate.cut(block)
    area=length*width-(4-pi)*r*r
    if open_end:
        assert angle==0 and x+length/2-r<=150<x+length/2
        area=(150-x+length/2-r)*width+pi*r*r/2
        assert x+length/2-r==150
    volume-=area*h

cut(25,100,0,16,34,10,5)
cut(75,100,10,6,34,10,5)
cut(136,100,0,16,38,10,5,open_end=True)
cut(25,60,0,16,30,8,4,90)
cut(75,60,9,7,34,10,5,30)
cut(125,60,0,5,34,10,5)
cut(25,20,11,5,34,10,5)
cut(25,20,0,6,34,10,5)
cut(75,20,0,16,36,22,4)
cut(125,20,12,4,38,16,8)
cut(125,20,0,12,32,8,4)
# Full-length dovetail. 60 degrees measured from the horizontal base.
offset=8/sqrt(3)
section_pts=[V(-1,y,z) for y,z in [(14,16),(26,16),(26+offset,8),(14-offset,8),(14,16)]]
plate=plate.cut(Part.Face(Part.makePolygon(section_pts)).extrude(V(152,0,0)))
volume-=150*8*(12+offset)
path=str(root/'slot-plate.step')
plate.exportStep(path)
model=Part.read(path)
assert model.isValid() and len(model.Solids)==1 and abs(model.Volume-volume)<1e-4
voids=stock.cut(model)
assert len(voids.Solids)==11
print('STEP',model.Volume,'removed solids',len(voids.Solids))

def xy(v):return [round(v.x,8),round(v.y,8)]
def extract(e):
    a,b=e.ParameterRange
    curve=e.Curve
    assert isinstance(curve,(Part.Line,Part.Circle))
    return [*xy(e.valueAt(a)),*xy(e.valueAt(b)),*xy(e.valueAt((a+b)/2)),
            *([*xy(curve.Center),round(b-a,10)] if isinstance(curve,Part.Circle) else [0,0,0])]
def section(solid,z):
    plane=Part.makePlane(150,160,V(0,0,z))
    face=solid.common(plane)
    assert len(face.Faces)==1 and len(face.Wires)==1
    return face,sorted(extract(e) for e in face.Edges)

rows=[]
volumes={}
for solid in voids.Solids:
    levels=sorted(set(round(v.Point.z,6) for v in solid.Vertexes))
    if solid.BoundBox.YMax<40:
        volumes[10]=solid.Volume
        assert levels==[8,16] and len(solid.Faces)==6
        assert all(isinstance(f.Surface,Part.Plane) for f in solid.Faces)
        for z in [8,10,12,14,16]:
            face,edges=section(solid,z)
            assert len(edges)==4 and abs(face.BoundBox.XLength-150)<1e-6
            assert abs(face.BoundBox.YLength-(12+2*(16-z)/sqrt(3)))<1e-6
            for edge in edges:rows.append([10,z,z,*edge])
        continue
    # The fixture only contains vertical extrusions with planar shoulders.
    assert all(isinstance(f.Surface,(Part.Plane,Part.Cylinder)) for f in solid.Faces)
    computed=0
    for low,high in zip(levels,levels[1:]):
        face,edges=section(solid,(low+high)/2)
        for t in [.1,.9]:
            assert section(solid,low+(high-low)*t)[1]==edges
        computed+=face.Area*(high-low)
        p=face.CenterOfGravity
        site=int(p.x//50)+3*(3-int(p.y//40))+1
        for edge in edges:rows.append([site,low,high,*edge])
    volumes[site]=volumes.get(site,0)+solid.Volume
    assert abs(computed-solid.Volume)<1e-4
tee=Part.read(str(root/'grooves'/'tee.step'))
removed=Part.makeBox(66,40,16,V(0,-20,0)).cut(tee)
volumes[11]=removed.Volume
levels=sorted(set(v.Point.z for v in removed.Vertexes))
for a,b in zip(levels,levels[1:]):
    face=removed.common(Part.makePlane(66,40,V(0,-20,(a+b)/2)))
    for e in face.Edges:rows.append([11,a,b,*extract(e)])
for row in rows:row.append(round(volumes[row[0]],6))
(root/'slot-walls.csv').write_text('site,low,high,ax,ay,bx,by,mx,my,cx,cy,sweep,volume\n'+
    ''.join(','.join(str(v) for v in row)+'\n' for row in sorted(rows)))
def project(direction):
    return [[i>=5,[xy(p) for p in e.discretize(Deflection=.008)]]
            for i,group in enumerate(TechDraw.projectEx(model,V(*direction))) if i in (0,1,3,5,6,8) for e in group.Edges]
(root/'slot-projection.json').write_text(json.dumps([project((0,0,1)),project((1,-1,1))]))

slices={}
for site,x,y,width,area in [(2,75,140,24,324),(7,25,60,24,274),(9,125,60,28,288),(10,75,20,40,640-8*(12+offset))]:
    face=model.common(Part.makePlane(width,16,V(x,y-width/2,0),V(1,0,0),V(0,1,0)))
    assert abs(face.Area-area)<1e-5,(site,face.Area)
    slices[site]=[[(p.y,p.z) for p in w.discretize(Deflection=.01)] for w in face.Wires]
(root/'slot-slices.json').write_text(json.dumps(slices))
