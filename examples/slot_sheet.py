#!/usr/bin/python3
"""Print the outlines read back from the synthetic groove models."""
import cairo, json
from math import sqrt,pi
from pathlib import Path
import holes as g
root=Path(__file__).parent
data=json.loads((root/'grooves.json').read_text())
# Link drawings to the correct solids even when the exported JSON is reordered.
order='straight tee dovetail key clip seal relief oil corner equal unequal outside inside deep cross step boss pocket light rib wall'.split()
by_name={part['name']:part for part in data}
if len(data)!=len(order) or set(by_name)!=set(order):
    raise ValueError('missing, duplicate or unexpected STEP reference')
data=[by_name[name] for name in order]
front,iso=json.loads((root/'slot-projection.json').read_text())
slices=json.loads((root/"slot-slices.json").read_text())
g.cairo=cairo
line,text,ink,teal,gray=g.line,g.text,g.ink,g.teal,g.gray
scale=72/25.4
surface=cairo.PDFSurface(str(root/'slots-A3.pdf'),420*scale,297*scale)
def page(title,num):
    global c
    c=g.c=cairo.Context(surface);c.scale(scale,scale)
    text(12,16,title,7.5,ink,True)
    text(330,15,f'槽类样件    /    A3   ·   0{num}   —   04',4.3,teal,True)
    line([(12,22),(408,22)],.45,teal)
    line([(12,276),(408,276)],.3,teal)
    text(12,285,'STEP 实体投影与剖面    /    尺寸单位 mm    /    示例参数仅用于识别与排版验证，不能按图量取或用于生产。',3.7,gray)
def fit(paths,x,y,w,h):
    xx,yy=zip(*(p for pts in paths for p in pts))
    k=min(w/(max(xx)-min(xx)),h/(max(yy)-min(yy)))
    return [[(x+(a-(min(xx)+max(xx))/2)*k,y-(b-(min(yy)+max(yy))/2)*k) for a,b in pts] for pts in paths]
def axon(obj,x,y,w,h):
    paths=[[(a*.5+b*sqrt(3)/2,b*.5-a*sqrt(3)/2) for a,b in p] for _,p in obj]
    scaled=fit(paths,x,y,w,h)
    for (hidden,_),points in sorted(zip(obj,scaled),key=lambda e:not e[0][0]):
        line(points,.19 if hidden else .4,gray if hidden else ink,[1.4,.85] if hidden else [])
def section(paths):
    c.save();c.set_fill_rule(cairo.FILL_RULE_EVEN_ODD);c.new_path()
    for p in paths:
        c.move_to(*p[0])
        for q in p[1:]:c.line_to(*q)
        c.close_path()
    c.clip()
    a,b,d,e=c.clip_extents()
    for t in range(int(a+b)-1,int(d+e)+2,3):line([(t-b,b),(t-e,e)],.15,gray)
    c.restore()
    for p in paths:line(p+[p[0]],.44)
page('九类槽结构   /   轴测与剖面',1)
notes=[
('直槽','宽 10   ·   总长 50   ·   深 6'),
('T 形槽','口宽 10   ·   底宽 20   ·   颈深 6   ·   总深 11'),
('燕尾槽','口宽 12   ·   深 8   ·   斜面与槽底夹角 60°'),
('轴上键槽','宽 8   ·   总长 44   ·   从轴顶起深 4'),
('外卡簧槽','宽 2   ·   槽底 Ø29   ·   右端留边 8'),
('端面密封槽','内径 Ø40   ·   外径 Ø48   ·   深 3'),
('轴肩退刀槽','宽 4   ·   槽底 Ø24   ·   紧靠轴肩'),
('环形油槽','4 处   ·   宽 3   ·   槽底 Ø29   ·   节距 13'),
('清角避让槽','型腔 40 × 24   ·   深 10   ·   四角各留 R3 避让')]
for i,(part,(name,label)) in enumerate(zip(data[:9],notes,strict=True)):
    x=13+134*(i%3);y=34+83*(i//3)
    text(x,y,f'0{i+1}',4.6,teal,True);text(x+10,y,name,5.3,ink,True)
    text(x+96,y,['横剖','横剖','横剖','横剖','轴向剖面','径向剖面','轴向剖面','轴向剖面','水平剖面'][i],3.65,gray)
    axon(part['iso'],x+29,y+31,55,48)
    section(fit(part['section'],x+94,y+31,57,46))
    text(x,y+64,label,4,ink)
    if i<6:line([(x,y+72),(x+122,y+72)],.2,(.68,.75,.77))
c.show_page()
page('安装板   /   十处槽与开窗',2)
text(14,33,'正面投影     150 × 160 × 16',4.5,teal,True)
for hidden,p in sorted(front,key=lambda item:not item[0]):
    if hidden and not (all(103<x<147 and 86<y<114 for x,y in p) or
        all(0<=x<=150 and (abs(y-9.3812)<.01 or abs(y-30.6188)<.01) for x,y in p)):continue
    line([(18+x*1.38,263-y*1.38) for x,y in p],.28 if hidden else .47,ink,[2,1] if hidden else [])
for i in range(9):
    x=18+1.38*(25+50*(i%3));y=263-1.38*(140-40*(i//3))
    text(x-32,y-17,f'0{i+1}',4.4,teal,True)
text(23,237,'10',4.4,teal,True)
axon(iso,321,87,152,113)
entries=['横向腰形通孔   34 × 10，圆心距 24','正面盲槽   34 × 10，深 6','右侧开口槽   宽 10，从右边向内 33，贯穿','竖向腰形通孔   30 × 8，圆心距 22','斜槽   34 × 10，深 7，与 X 轴成 30°','背面盲槽   34 × 10，深 5，正面用虚线','双面盲槽   34 × 10，正深 5，背深 6，余厚 5','圆角通窗   36 × 22，四角 R4','阶梯槽   38 × 16 深 4，下层 32 × 8 贯穿','燕尾槽   全长 150，口宽 12，深 8，夹角见下页']
for i,label in enumerate(entries):
    y=158+11.8*i
    text(239,y,f'{i+1:02}',4.2,teal,True);text(251,y,label,4.05)
c.show_page()
page('剖面复核   /   槽口、倒扣与剩余壁厚',3)
def dim(x1,x2,y,ext,label):
    for x,k in [(x1,1),(x2,-1)]:
        line([(x,ext),(x,y+(-2 if y<ext else 2))],.21)
        line([(x+3*k,y-.55),(x,y),(x+3*k,y+.55)],.37)
    line([(x1,y),(x2,y)],.22)
    text((x1+x2)/2-1.4*len(label),y-2,label,4.6,ink,True)
text(14,35,'10    燕尾槽横剖面',5.7,teal,True)
section(fit(slices['10'],134,102,240,96))
dim(98,170,44,54,'12')
dim(134-6*(6+8/sqrt(3)),134+6*(6+8/sqrt(3)),162,102,'(21.24)')
line([(254,54),(270,54)],.2);line([(199,102),(270,102)],.2)
line([(267,54),(267,102)],.22)
for y,k in [(54,1),(102,-1)]:line([(266.5,y+3*k),(267,y),(267.5,y+3*k)],.34)
text(270,80,'8',4.6,ink,True)
c.set_line_width(.32);c.set_source_rgb(*teal);c.new_path();c.arc(134-6*(6+8/sqrt(3)),102,23,-pi/3,0);c.stroke()
text(92,88,'60°',5.3,teal,True)
for j,s in enumerate(['槽口宽 12，深 8。','角度以水平槽底为基准。','两侧各外扩约 4.62。','底宽为推算值，括号内仅供参考。','长度方向两端开口，板厚方向留底。']):
    text(289,61+j*16,s,4.35,ink,j==0)
line([(12,174),(408,174)],.28,teal)
for i,(name,paths,desc) in enumerate([
    ('02    正面盲槽',slices['2'],'深 6，底部剩余 10'),
    ('07    正反面同位盲槽',slices['7'],'中间保留 5，不能标贯穿'),
    ('09    阶梯通槽',slices['9'],'上层宽 16 深 4，下层宽 8 贯穿')]):
    x=16+134*i
    text(x,187,name,4.9,teal,True);section(fit(paths,x+56,224,103,56));text(x,266,desc,4.2)
c.show_page()
page('扩展样件   /   边缘、通道与实体轮廓',4)
more=[
 ('等距倒角','两边各 3，45°'),('非等距倒角','水平 6，竖向 3'),
 ('外圆角','外缘 R6'),('内圆角','台阶根部 R5'),
 ('深孔','Ø4，沿长度方向贯穿 66'),('交叉孔','Ø4 与 Ø6 在板厚中面相交'),
 ('台阶','台阶宽 20，高 12'),('凸台','Ø24，高 12'),
 ('型腔','40 × 24，深 10'),('减重腔','两处 26 × 30，底厚 4'),
 ('加强筋','筋厚 4，高 14'),('薄壁结构','侧壁和底面均厚 2')]
for i,(part,(name,label)) in enumerate(zip(data[9:],more,strict=True)):
    x=12+100*(i%4);y=34+82*(i//4)
    text(x,y,f'{i+1:02}',4.5,teal,True)
    text(x+10,y,name,5.1,ink,True)
    axon(part['iso'],x+22,y+31,43,47)
    section(fit(part['section'],x+71,y+31,43,47))
    text(x,y+63,label,3.95)
    if i<8:line([(x,y+71),(x+93,y+71)],.24,(.68,.75,.77))
c.show_page()
surface.finish()
