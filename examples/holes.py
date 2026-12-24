#!/usr/bin/python3
"""Self-contained synthetic print references. Requires pycairo and Noto Sans CJK SC."""
from math import pi, tan, radians
from pathlib import Path

# Depth from the upper face, diameter. Same-depth pairs are annular shoulders.
tip=8/(2*tan(radians(59)))
holes=[
 ('普通通孔','Ø8 贯穿','两端同径',[(0,8),(20,8)]),
 ('平底盲孔','Ø10 深 12','底面平直',[(0,10),(12,10)]),
 ('钻尖盲孔','Ø8 深 12 · 118°','深度按完整圆柱段',[(0,8),(12,8),(12+tip,0)]),
 ('正面平底沉孔','Ø7 通 · 沉孔 Ø13 深 5','正面外圆用实线',[(0,13),(5,13),(5,7),(20,7)]),
 ('背面平底沉孔','Ø7 通 · 背面 Ø13 深 5','背面外圆用虚线',[(0,7),(15,7),(15,13),(20,13)]),
 ('锥形沉孔','Ø7 通 · 孔口 Ø14 × 90°','锥面位于孔口',[(0,14),(3.5,7),(20,7)]),
 ('多级阶梯孔','Ø6 通 · Ø10 深 10 · Ø15 深 4','各深度均从上表面起算',[(0,15),(4,15),(4,10),(10,10),(10,6),(20,6)]),
 ('圆锥通孔','小端 Ø8 · 锥度 1∶10','直径沿全长连续变化',[(0,10),(20,8)]),
 ('圆柱销孔','Ø8 H7 贯穿','配合由设计指定',[(0,8),(20,8)]),
 ('通螺纹孔','M10 × 1.5 - 6H 贯穿','细线示意螺纹大径',[(0,8.5),(20,8.5)],20),
 ('盲螺纹孔','M10 × 1.5 - 6H 深 12','底孔 Ø8.5 深 16 · 118°',[(0,8.5),(16,8.5),(16+tip*8.5/8,0)],12),
 ('锥底沉孔','Ø8 深 14 · Ø14 直段深 4','锥底 90°，孔底钻尖 118°',[(0,14),(4,14),(7,8),(14,8),(14+tip,0)])]
ink=(.055,.12,.18)
teal=(.01,.37,.4)
gray=(.26,.33,.38)
def line(points,w=.34,col=ink,dash=()):
 c.set_source_rgb(*col);c.set_dash(dash);c.set_line_width(w)
 c.move_to(*points[0])
 for p in points[1:]:c.line_to(*p)
 c.stroke()
def text(x,y,s,h,col=ink,bold=False):
 c.select_font_face('Noto Sans CJK SC',cairo.FONT_SLANT_NORMAL,cairo.FONT_WEIGHT_BOLD if bold else cairo.FONT_WEIGHT_NORMAL)
 c.set_font_size(h);c.set_source_rgb(*col);c.move_to(x,y);c.show_text(s)
def draw(i,x,y,width):
 name,label,help_,profile,*thread=holes[i]
 c.save();c.translate(x,y)
 line([(0,0),(width,0)],.35,teal)
 text(0,7,f'{i+1:02}',4.2,teal,True);text(9,7,name,5,ink,True)
 k=1.42
 def ring(r,hidden=False,thin=False):
  c.set_line_width(.2 if thin else .47);c.set_dash([1.8,.95] if hidden else [])
  c.set_source_rgb(*ink);c.new_path();c.arc(0,0,r*k,.35 if thin else 0,1.61*pi if thin else 2*pi);c.stroke()
 c.save();c.translate(width*.225,27)
 for d in sorted({d for _,d in profile if d>0}):ring(d/2,d>profile[0][1])
 if thread:ring(5,thin=True)
 for j in range(2):
  line([(-13,0),(13,0)],.17,gray,[7,1,1,1]);c.rotate(pi/2)
 c.restore()
 c.save();c.translate(width*.716,27-10*k)
 for sign in [-1,1]:
  c.save();c.scale(sign,1)
  wall=[(d*k/2,z*k) for z,d in profile]
  shape=[(18,0)]+wall
  if profile[-1][0]<20:shape.extend([(0,wall[-1][1]),(0,20*k)])
  shape.append((18,20*k))
  c.save();c.move_to(*shape[0])
  for p in shape[1:]:c.line_to(*p)
  c.close_path();c.clip()
  for j in range(-32,22,2):
   a=j if sign>0 else 18-j
   line([(a,0),(a+sign*30,30)],.14,gray)
  c.restore()
  line([(18,0)]+wall+([(0,wall[-1][1])] if profile[-1][0]<20 else []),.47)
  line([(0 if profile[-1][0]<20 else wall[-1][0],20*k),(18,20*k)],.47)
  line([(18,0),(18,20*k)],.27)
  if thread:
   z=thread[0]*k
   line([(5*k,0),(5*k,z)],.2)
   if thread[0]<20:line([(4.25*k,z),(5*k,z)],.45)
  c.restore()
 line([(0,-2),(0,20*k+2)],.17,gray,[7,1,1,1]);c.restore()
 text(0,49,label,4.05,ink,True);text(0,55,help_,3.6,gray)
 c.restore()

def render(a4):
 global cairo
 import cairo
 global c
 w,h,cols,rows=(210,297,2,3) if a4 else (420,297,4,3)

 n=cols*rows
 unit=72/25.4
 surface=cairo.PDFSurface(str(Path(__file__).parent/f"holes-{'A4' if a4 else 'A3'}.pdf"),w*unit,h*unit)
 for start in range(0,len(holes),n):
  c=cairo.Context(surface);c.scale(unit,unit)
  text(12,17,'安装板孔型对照',7.8,ink,True)
  text(w-55,16,f"A4   /   {start//n+1:02}   —   02" if a4 else 'A3   /   02   —   02',4.2,teal,True)
  text(12,27,'左侧为正面投影，右侧为轴向剖面。板厚 20 mm，尺寸为示例。',3.8,gray)
  for i in range(n):
   cell=(w-16)/cols
   draw(i+start,12+(i%cols)*cell,38+(i//cols)*78,cell-9)
  line([(12,271),(w-12,271)],.3,teal)
  text(12,279,'复核要点    孔口方向、有效深度、角度、螺纹与配合均需核实。',3.7,teal,True)
  text(12,286,'示意图仅供比较，不按比例量取，不用于生产。',3.5,gray)
  c.show_page()
 surface.finish()
if __name__=='__main__':
 render(True);render(False)
