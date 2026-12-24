#!/usr/bin/python3
"""Draw the three actual model projections and the explicit sample hole schedule."""
import cairo
import json
from math import pi
from pathlib import Path
import holes as g
root=Path(__file__).parent
front,side,iso=json.loads((root/'projection.json').read_text())
unit=72/25.4
out=cairo.PDFSurface(str(root/'plate-A3.pdf'),420*unit,297*unit)
g.c=c=cairo.Context(out)
c.scale(unit,unit)
g.cairo=cairo
line,text,ink,teal,gray=g.line,g.text,g.ink,g.teal,g.gray
text(13,16,'安装板  /  十二种孔型',7.3,ink,True)
text(285,15,'120 × 90 × 20 mm     ·     A3     /     01   —   02',4.5,teal,True)
line([(13,21),(407,21)],.45,teal)
def projected(view,map_xy,hidden):
    for is_hidden,pts in sorted(view,key=lambda item:not item[0]):
        if is_hidden and not hidden(pts):continue
        line([map_xy(x,y) for x,y in pts],.26 if is_hidden else .45,gray if is_hidden else ink,[1.8,1] if is_hidden else [])
def rear(pts):
    return all(abs((x-15)**2+(y-45)**2-6.5**2)<.01 for x,y in pts)
assert any(h and rear(p) for h,p in front)
projected(front,lambda x,y:(43+1.5*x,176-1.5*y),rear)
projected(side,lambda x,y:(279-1.5*x,176+1.5*y),lambda pts:False)
# Rotate the orthogonal projection in its own plane so that the plate normal points upward.
from math import sqrt
def orient(x,y):
    return ((x+14.1421356)*.5+y*sqrt(3)/2, (x+14.1421356)*sqrt(3)/2-y*.5)
# In this projection local Z is (-1/sqrt(2),-1/sqrt(6)).
pts=[orient(x,y) for _,path in iso for x,y in path]
mx,my=[(min(a)+max(a))/2 for a in zip(*pts)]
def place(x,y):
    a,b=orient(x,y)
    return (345+(a-mx)*.78,110+(b-my)*.78)
projected(iso,place,lambda pts:True)
def dim(a,b,y,label):
    for x in (a,b):
        line([(x,40),(x,y-2)],.2)
        d=1 if x==a else -1
        line([(x+d*3,y-.5),(x,y),(x+d*3,y+.5)],.32)
    line([(a,y),(b,y)],.24)
    text((a+b)/2-3,y-1.6,label,4.1)
dim(43,223,32,'120')
dim(249,279,32,'20')
for i in range(12):
    x,y=65.5+45*(i%4),63.5+45*(i//4)
    for dx,dy in [(14,0),(0,14)]:
        line([(x-dx,y-dy),(x+dx,y+dy)],.16,gray,[6,1,1,1])
    if i in (9,10):
        c.new_path();c.arc(x,y,7.5,.35,1.61*pi);c.set_dash([]);c.set_line_width(.22);c.stroke()
    text(x+11,y-10,f'{i+1:02}',4.35,teal,True)
for x in (0,15,45,75,105):
    a=43+1.5*x
    line([(a,177),(a,183)],.22)
    text(a-2,188,str(x),4)
for y in (0,15,45,75,90):
    b=176-1.5*y
    line([(34,b),(42,b)],.22)
    text(25,b+1.4,str(y),4)
text(13,198,'孔心坐标从左下角起算，向右为 X，向上为 Y。',3.9,gray)
text(244,188,'侧视',4,gray)
text(309,188,'轴测  /  隐藏线可见',4,gray)
line([(13,203),(407,203)],.38,teal)
for i,(name,label,hint,profile,*thread) in enumerate(g.holes):
    x=13+99*(i%4)
    y=210+21*(i//4)
    text(x,y,f'{i+1:02}   '+name,4.1,teal,True)
    text(x,y+6,label,4.05,ink,True)
    text(x,y+11.4,hint,3.35,gray)
line([(13,270),(407,270)],.38,teal)
text(13,278,'模型仅含螺纹底孔。10、11 的螺纹要求与 09 的配合为样件指定信息，不能从孔径推断。',3.8,ink)
text(13,286,'合成测试板    /    STEP 投影与预期标注对照    /    单位 mm    /    请勿按图量取或用于生产',3.6,gray)
c.show_page()
out.finish()
