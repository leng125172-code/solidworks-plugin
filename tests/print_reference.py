"""Offline print masters, intentionally separate from native drawing evidence."""
import argparse
import math
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
import cairo
import corner_proof
import print_iso
import print_h13

MM = 72 / 25.4
OUT = Path(__file__).resolve().parents[1]/'docs'/'PrintReference.pdf'
NAMES = dict(holes='共用坐标孔板', bores='正反沉孔板', dual='横竖双槽板',
             triple='并排三槽板', h13='十二孔试验板')
X, Y = 45, 127  # left, bottom of the 80 x 50 front view
HIDDEN = (1.4, .8)
CENTER = (5, .9, 1, .9)


class Plate:
    def __init__(self,c):
        self.c=c
        c.select_font_face('Noto Sans CJK SC')
        c.set_line_join(cairo.LINE_JOIN_ROUND)

    def line(self,*pts,w=.21,dash=(),fill=False):
        c=self.c
        c.set_dash(dash)
        c.set_line_width(w)
        c.move_to(*pts[0])
        for p in pts[1:]:
            c.line_to(*p)
        if fill:
            c.fill()
        else:
            c.stroke()

    def label(self,x,y,t,h=4,angle=0):
        c=self.c
        c.save()
        c.translate(x,y)
        c.rotate(math.radians(angle))
        c.set_font_size(h)
        a,b,w,k,*_=c.text_extents(str(t))
        c.move_to(-a-w/2,-b-k/2)
        c.show_text(str(t))
        c.restore()

    def arrow(self,p,q):
        x,y=p
        a,b=q
        n=math.hypot(a-x,b-y)
        u,v=(a-x)/n,(b-y)/n
        self.line(p,(x+3*u+.52*v,y+3*v-.52*u),(x+3*u-.52*v,y+3*v+.52*u),fill=True)

    def ring(self,x,y,r,hidden=False):
        c=self.c
        c.set_dash(HIDDEN if hidden else ())
        c.set_line_width(.23 if hidden else .45)
        c.new_sub_path()
        c.arc(x,y,r,0,2*math.pi)
        c.stroke()

    def cross(self,x,y,r):
        for dx,dy in [(r+1.1,0),(0,r+1.1)]:
            self.line((x-dx,y-dy),(x+dx,y+dy),w=.15,dash=CENTER if r>4 else ())

    def leader(self,x,y,r,left,right,level,text,second=None):
        # Pick the edge along the ray from the centre to the shelf.
        x,y=X+x,Y-y
        a=right if x>(left+right)/2 else left
        f=r/math.hypot(a-x,level-y)
        p=x+(a-x)*f,y+(level-y)*f
        self.line(p,(a,level),(left if a==right else right,level))
        self.arrow(p,(a,level))
        self.label((left+right)/2,level-3,text)
        if second:
            self.label((left+right)/2,level+3.2,second,3.8)

    def dimension(self,a,b,y,base,t,rotate=False):
        def pt(x,y):
            return (y,x) if rotate else (x,y)
        for x,end in [(a,b),(b,a)]:
            self.line(pt(x,base),pt(x,y-2))
            self.arrow(pt(x,y),pt(end,y))
        self.line(pt(a,y),pt(b,y))
        self.label(*pt((a+b)/2,y-3.5),t,angle=-90 if rotate else 0)

    def ordinate(self,positions,vertical):
        # Position in the part and start of the witness in part coordinates.
        def pt(a,b):
            return (X+80+b,Y-a) if vertical else (X+a,Y+b)
        vals=sorted(positions)
        rail=15
        offsets={a:a for a in vals}
        if len(vals)>=7:
            # Spread the dense chain as one group, including the top outline.
            group=[a for a in vals if 20<=a<=50]
            mid=(group[-1]+group[0])/2
            for i,a in enumerate(group):
                offsets[a]=mid+7*(i-(len(group)-1)/2)
        self.line(pt(0,rail),pt(offsets[vals[-1]],rail))
        self.ring(*pt(0,rail),.65)
        for i,a in enumerate(vals):
            adj=offsets[a]
            self.line(pt(a,positions[a]),pt(a,4),pt(adj,11),pt(adj,rail+1))
            if i:
                self.arrow(pt(adj,rail),pt(adj-2,rail))
            self.label(*pt(adj,rail+5),a,angle=0 if vertical else -90)

    def slot(self,x,y,u,v,d):
        c=self.c
        r=d/2
        c.save()
        c.translate(X+x,Y-y)
        if x==u:
            c.rotate(-math.pi/2)
        run=u-x+v-y
        c.set_dash(())
        c.set_line_width(.45)
        c.arc(0,0,r,math.pi/2,math.pi*1.5)
        c.arc(run,0,r,-math.pi/2,math.pi/2)
        c.close_path()
        c.stroke()
        self.line((-r-1,0),(run+r+1,0),w=.16,dash=CENTER)
        for a in [0,run]:
            self.line((a,-r-1),(a,r+1),w=.16)
        c.restore()

    def side(self,bores,slots):
        sx=171
        levels=set()
        for x,y,a,b,d,_ in bores:
            for start in (y-d/2,y+d/2):
                levels.add((start,a,start,b))
            if a:
                levels.add((y-d/2,a,y+d/2,a))
            if b<8:
                levels.add((y-d/2,b,y+d/2,b))
        for x,y,u,v,d in slots:
            for pos in (y-d/2,v+d/2):
                levels.add((pos,0,pos,8))
        for y,a,v,b in sorted(levels):
            self.line((sx+a,Y-y),(sx+b,Y-v),w=.2,dash=HIDDEN)
        self.line((sx,Y),(sx+8,Y),(sx+8,Y-50),(sx,Y-50),(sx,Y),w=.5)
        self.dimension(sx,sx+8,66,76,'8')

    def front(self,kind):
        bores,slots=print_iso._features(kind)
        xs={0:1,80:1}
        ys={0:1,50:1}
        def witness(x,y,r):
            xs[x]=max(xs.get(x,-100),-y+r+1)
            ys[y]=max(ys.get(y,-100),x-80+r+1)
        self.line((X,Y),(X+80,Y),(X+80,Y-50),(X,Y-50),(X,Y),w=.5)
        centers={}
        for x,y,a,b,d,_ in bores:
            centers[x,y]=max(d/2,centers.get((x,y),0))
            self.ring(X+x,Y-y,d/2,a>0 and b==8 and d>4)
        for (x,y),r in centers.items():
            self.cross(X+x,Y-y,r)
            witness(x,y,r)
        for x,y,u,v,d in slots:
            self.slot(x,y,u,v,d)
            witness(x,y,d/2)
            witness(u,v,d/2)
        self.ordinate(xs,False)
        self.ordinate(ys,True)
        self.side(bores,slots)
        if kind=='holes':
            self.leader(20,45,2.5,16,43,68,'Ø5 贯穿')
            self.leader(20,20,1.5,14,42,117,'6 × Ø3 贯穿')
        elif kind=='bores':
            self.leader(13,38,4,15,47,60,'2 × Ø4 贯穿','沉孔 Ø8 深 3')
            self.leader(50,38,4,57,91,54,'Ø4 贯穿','反面沉孔 Ø8 深 3')
            self.leader(67,38,4,120,149,61,'Ø4 贯穿','沉孔 Ø8 深 4')
            self.leader(13,12,5,14,41,99,'Ø4 贯穿','沉孔 Ø10 深 3')
            self.leader(30,12,2,16,41,131,'Ø4 贯穿')
            self.leader(50,12,2,80,108,105,'Ø4 平底深 3')
        else:
            self.leader(15,35,3,14,42,78,'2 × Ø6 贯穿')
            for x,y,u,v,d in slots:
                if x==u:
                    lane=52 if kind=='triple' and x==70 else 62
                    self.dimension(X+x-d/2,X+x+d/2,lane,Y-v-1,d)
                else:
                    self.dimension(Y-y-d/2,Y-y+d/2,32,X+x-1,d,True)

    def details(self,kind):
        # Reference-only enlarged view or inspection dimensions in parentheses.
        if kind=='bores':
            self.label(74,158,'上排孔轴截面   Y = 38   /   1:1',3.7)
            for x0,x1 in [(0,13),(13,30),(30,50),(50,67),(67,80)]:
                def wall(x,s):
                    if x in (0,80): return [(x,0),(x,8)]
                    if x==50: return [(x+2*s,0),(x+2*s,5),(x+4*s,5),(x+4*s,8)]
                    h=4 if x==67 else 3
                    return [(x+4*s,0),(x+4*s,h),(x+2*s,h),(x+2*s,8)]
                pts=[(34+x,166+z) for x,z in wall(x0,1)+wall(x1,-1)[::-1]]
                c=self.c
                c.save()
                c.new_path()
                for p in pts: c.line_to(*p)
                c.close_path()
                c.clip()
                for x in range(30,124,2):
                    self.line((x,166),(x-8,174),w=.14)
                c.restore()
                self.line(*pts,pts[0],w=.41)
            for x in (13,30,50,67):
                self.line((34+x,164),(34+x,176),w=.15,dash=CENTER)
            self.label(74,183,'上侧为正面，第三孔从反面沉孔',3.5)
        elif kind=='holes':
            self.label(67,158,'斜排小孔局部（三孔）   /   2:1',3.7)
            for i in range(3):
                self.ring(35+i*10,185-i*10,3)
                self.cross(35+i*10,185-i*10,3)
            self.label(88,171,'相邻孔中心增量',3.7)
            self.label(88,181,'X (5)     Y (5)',4.3)
        else:
            self.label(66,157,'腰形槽均贯穿，槽端为半圆',4)
            rows=([('横槽','(12)','(22)'),('竖槽','(20)','(30)')] if kind=='dual' else
                  [('左、中槽','(20)','(30)'),('右槽','(20)','(28)')])
            for i,row in enumerate([('位置','圆心距','总长')]+rows):
                for x,t in zip([34,66,98],row):
                    self.label(x,166+8*i,t,3.7)
                self.line((18,170+8*i),(114,170+8*i),w=.18)
            self.line((18,162),(114,162),w=.32)
            for x in (18,50,82,114): self.line((x,162),(x,186),w=.18)


def build(path=OUT):
    with cairo.PDFSurface(str(path),210*MM,297*MM) as pdf:
        pdf.set_metadata(cairo.PDF_METADATA_CREATE_DATE,'2026-12-30T00:00:00Z')
        pdf.set_metadata(cairo.PDF_METADATA_TITLE,'安装板出图参考 · 第五页 R2')
        for i,(kind,name) in enumerate(NAMES.items(),1):
            wide=kind=='h13'
            width=420 if wide else 210
            pdf.set_size(width*MM,297*MM)
            c=cairo.Context(pdf)
            c.scale(MM,MM)
            corner_proof.sheet(c,'REF-05-R2' if wide else 'REF-0%d-R1'%i,name,'0%d'%i,frame_only=True,width=width)
            plate=Plate(c)
            if wide:
                print_h13.draw(c)
                print_iso.draw(c,kind,352,201,.4)
                plate.label(390,211,'轴测  2:5')
            else:
                plate.front(kind)
                plate.details(kind)
                primary=kind=='holes'
                print_iso.draw(c,kind,166,161,.8 if primary else .75)
                plate.label(166,196 if primary else 193,'轴测  4:5' if primary else '轴测  3:4',3.6)
            c.show_page()


def split(source, directory):
    """Separate paper sizes for printers without automatic tray selection."""
    directory.mkdir(parents=True,exist_ok=True)
    with TemporaryDirectory(dir=directory) as tmp:
        tmp=Path(tmp)
        subprocess.run(['pdfseparate',str(source),str(tmp/'page-%d.pdf')],check=True)
        pages=[tmp/f'page-{i}.pdf' for i in range(1,6)]
        if set(tmp.glob('page-*.pdf'))!=set(pages):
            raise ValueError('expected four A4 sheets and one A3 sheet')
        subprocess.run(['pdfunite',*map(str,pages[:4]),str(tmp/'A4.pdf')],check=True)
        pages[4].rename(tmp/'A3.pdf')
        for name in ('A4.pdf','A3.pdf'):
            (tmp/name).replace(directory/name)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--split',type=Path,help='also write A4.pdf and A3.pdf to this directory')
    args=parser.parse_args()
    build()
    if args.split:
        split(OUT,args.split)
