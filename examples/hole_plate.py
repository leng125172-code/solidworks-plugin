"""Generate a synthetic plate with FreeCAD's Python modules. Threads are pilot holes."""
from math import pi
from pathlib import Path
import FreeCAD as App
import Part
from holes import holes
V=App.Vector
root=Path(__file__).parent
plate=Part.makeBox(120,90,20)
expected=plate.Volume
samples=[]
for i,(name,label,info,profile,*thread) in enumerate(holes):
    x,y=15+30*(i%4),75-30*(i//4)
    for (z,d),(end,d2) in zip(profile,profile[1:]):
        if end==z:
            continue
        p=V(x,y,20-z)
        h=end-z
        direction=V(0,0,-1)
        cutter=Part.makeCylinder(d/2,h,p,direction) if d==d2 else Part.makeCone(d/2,d2/2,h,p,direction)
        plate=plate.cut(cutter)
        expected-=pi*h*(d*d+d*d2+d2*d2)/12
        r=(d+d2)/4
        for offset in [-.1,.1]:
            samples.append((V(x+r+offset,y,20-z-h/2),offset>0))
    if profile[-1][0]<20:
        samples.append((V(x,y,20-profile[-1][0]-.1),True))
def check(shape):
    assert len(shape.Solids)==1 and shape.isValid()
    assert abs(shape.Volume-expected)<1e-4
    for p,inside in samples:
        assert shape.isInside(p,1e-6,False)==inside
check(plate)
file=str(root/'hole-plate.step')
plate.exportStep(file)
check(Part.read(file))
print('PASS round trip',len(samples),'points',round(expected,4),'mm3')

# Store 2D hidden-line projections separately from the annotated PDF.
import json
import TechDraw
def project(v):
    strokes=[]
    for i,group in enumerate(TechDraw.project(Part.read(file),V(*v))):
        for e in group.Edges:
            pts=e.discretize(Deflection=0.008)
            strokes.append([i>=2,[[round(p.x,5),round(p.y,5)] for p in pts]])
    return strokes
views=[project(v) for v in [(0,0,1),(1,0,0),(1,-1,1)]]
(root/'projection.json').write_text(json.dumps(views))

# Extract actual wall sections after STEP round trip. No callout strings,
# thread metadata or tolerances are read from the expected schedule here.
walls=[]
for face in Part.read(file).Faces:
    if not isinstance(face.Surface,(Part.Cylinder,Part.Cone)):
        continue
    rings=sorted((round(20-e.BoundBox.ZMin,6),round(e.BoundBox.XLength,6),
                  round(e.BoundBox.Center.x,6),round(e.BoundBox.Center.y,6))
                 for e in face.Edges if isinstance(e.Curve,Part.Circle))
    assert len(rings)==2 and rings[0][2:]==rings[1][2:]
    a,b=rings
    walls.append((a[2],a[3],a[0],b[0],a[1],b[1]))
(root/'sections.csv').write_text('x,y,start,end,diameterStart,diameterEnd\n'+
    ''.join(','.join(str(v) for v in row)+'\n' for row in sorted(walls)))
