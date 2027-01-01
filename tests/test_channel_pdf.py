"""P05/P06 scalar contracts only. No synthetic PDF or native pass credit."""
import math
import unittest

from check_channel_pdf import _text, check_print
from test_h13_callouts import dia

H,V=(1,0),(0,-1)
PT=72/25.4


def case(cross=True,width=420,side_x=165):
    words=[]
    lines=[]
    def point(x,y):
        return x*PT,y*PT
    def label(s,x,y,axis=H,w=4):
        box=(x,y-4,x+w,y+1) if axis==H else (x-4,y-w,x+1,y)
        words.append((s,tuple(v*PT for v in box),axis,point(x,y)))
    def line(x,y,u,v):
        lines.append((point(x,y),point(u,v)))
    def dim(length,lo,base,axis=H):
        mid=lo+length/2
        if axis==H:
            line(lo,base,lo+length,base)
            label(str(length),mid-2,base-1)
        else:
            line(base,lo,base,lo+length)
            label(str(length),base-1,mid+2,V)
    def callout(s,x,y,cx,r):
        label(s,x,y-1,w=18)
        cy=70 if r==2 else 158
        length=math.hypot(x-6-cx,y-cy)
        ux,uy=(x-6-cx)/length,(y-cy)/length
        a,b=cx+r*ux,cy+r*uy
        line(cx-r*ux,cy-r*uy,a,b)
        line(a,b,x-6,y)
        line(x-6,y,x+18,y)
        for delta in (.5,-.5):
            line(a,b,a+4*ux-delta*uy,b+4*uy+delta*ux)
        circle=[point(cx+r*math.cos(i*math.tau/36),cy+r*math.sin(i*math.tau/36)) for i in range(36)]
        lines.extend(zip(circle,circle[1:]+circle[:1]))
        for a,b in dia(x-2.3,y-2.5):
            line(*a,*b)
    label('比例',width-88,249,w=10)
    label('1:1',width-87,258,w=8)
    label('A',40,46)
    label('A',90,46)
    label('A-A',59,190,w=8)
    dim(66,30,33)
    dim(40,50,18,V)
    dim(16,136,37)
    dim(8,144,101)
    dim(20,70,126,V)
    callout('4贯穿 X+端',side_x,38,144,2)
    if cross:
        dim(33,30,176)
        dim(8,150,20,V)
        line(30,150,96,150)
        line(30,166,96,166)
        callout('6贯穿 Y+端',110,134,63,3)
    return words,lines


def check(words,lines,width=420,mode='engcrosschannelpart',ratio='1:1',sheet=None):
    return check_print(words,lines,ratio,mode,sheet or str(width)+'x297',width*PT,297*PT)


class ChannelPdf(unittest.TestCase):
    def test_two_entries_and_paper(self):
        for cross in (True,False):
            for suffix in ('part','drawing'):
                for width in (420,210):
                    mode='eng'+('cross' if cross else 'deep')+'channel'+suffix
                    check(*case(cross,width),width=width,mode=mode)
        for params in (dict(mode='engwrongpart'),dict(sheet='210x297'),dict(ratio='2:1'),
                       dict(ratio='1:0'),dict(mode='engdeepchannelpart')):
            with self.subTest(params=params),self.assertRaises(ValueError):
                check(*case(),**params)

    def test_native_signed_label_spacing(self):
        words,lines=case()
        for i in (10,13):
            text,*geometry=words[i]
            words[i]=(text.replace("贯穿"," 贯穿"),*geometry)
        check(words,lines)
        for bad in ("4  贯穿 X+端","4 0贯穿 X+端","4 贯穿 X-端","4 贯穿 Y+端","4 贯穿 X+"):
            with self.subTest(label=bad),self.assertRaises(ValueError):
                check(words[:10]+[(bad,*words[10][1:])]+words[11:],lines)
        # Preserve the rejection which exposed the miscentred R206/R207 text.
        s,(x,y,u,v),axis,(a,b)=words[8]
        dx=4*PT
        words[8]=(s,(x+dx,y,u+dx,v),axis,(a+dx,b))
        with self.assertRaisesRegex(ValueError,'channel printed span 8H'):
            check(words,lines)

    def test_required_text_axis_and_entry(self):
        words,lines=case()
        for index in range(len(words)):
            with self.subTest(index=index),self.assertRaises(ValueError):
                check(words[:index]+words[index+1:],lines)
        for index,wrong in ((1,'2:1'),(4,'B-B'),(10,'4贯穿X-端'),(10,'4贯穿Y+端'),
                            (10,'4'),(10,'Ø4贯穿X+端'),(13,'6盲孔Y+端'),(13,'6贯穿X+端'),
                            (13,'6贯穿Y-端'),(13,'6贯穿Y+'),(13,'6贯穿Y+端端')):
            modified=words.copy()
            modified[index]=(wrong,*words[index][1:])
            with self.subTest(index=index,wrong=wrong),self.assertRaises(ValueError):
                check(modified,lines)
        for index in (5,6,7,8,9,11,12):
            modified=words.copy()
            s,b,d,p=words[index]
            modified[index]=(s,b,V if d==H else H,p)
            with self.subTest(index=index),self.assertRaises(ValueError):
                check(modified,lines)

    def test_separate_runs_and_distinct_positions(self):
        words,lines=case()
        s,b,d,p=words[10]
        words[10]=('4',(b[0],b[1],b[0]+2*PT,b[3]),d,p)
        def suffix(gap):
            x=b[0]+(2+gap)*PT
            return ('贯穿 X+端',(x,b[1],b[2]+gap*PT,b[3]),d,(x,p[1]))
        check(words+[suffix(.5)],lines)
        with self.assertRaises(ValueError):
            check(words+[suffix(6)],lines)
        words,lines=case()
        duplicate=words.copy()
        duplicate[3]=duplicate[2]
        with self.assertRaises(ValueError):
            check(duplicate,lines)
        # Move the horizontal 8 and its underline together by one mm.
        s,b,d,p=words[8]
        words[8]=(s,(b[0]+PT,b[1],b[2]+PT,b[3]),d,(p[0]+PT,p[1]))
        lines[3]=tuple((x+PT,y) for x,y in lines[3])
        with self.assertRaises(ValueError):
            check(words,lines)

    def test_side_leader_must_clear_section_rail(self):
        with self.assertRaisesRegex(ValueError,'channel leader crosses thickness'):
            check(*case(side_x=155))

    def test_strokes_and_position(self):
        words,lines=case()
        # Delete each dimension, edge, leader and each stroke of each Ø.
        for index in range(len(lines)):
            with self.subTest(index=index),self.assertRaises(ValueError):
                check(words,lines[:index]+lines[index+1:])
        shifted=lines.copy()
        shifted[5]=tuple((x,y+PT) for x,y in lines[5])
        with self.assertRaises(ValueError):
            check(words,shifted)
        for i in (0,5,6,7):
            with self.assertRaises(ValueError):
                check(words,lines+[lines[i]])

    def test_two_sign_streams(self):
        t=b'BT\n/helv 14 Tf\n1 0 0 1 50 60 Tm\n(8) Tj\nET'
        pen=b'\n0 0 0 RG\n0.51 w'
        gap=b'\nq 1 0 0 1 10 10 cm\n0 0 m\n1 1 l\nS\nQ\n'
        stream=t+pen+gap+t+gap+t
        layer=_text(stream,2)
        self.assertEqual((layer.count(b'BT'),layer.count(b'ET'),layer.count(b'(8)')),(1,1,3))
        for bad,n in ((stream,1),(stream.replace(b'Q',b''),2),(stream[:-2],2),
                      (stream.replace(b'1 0 0 1 10',b'0 0 0 1 10'),2),(stream+b'BT',2)):
            with self.assertRaises(ValueError):
                _text(bad,n)


if __name__=='__main__':
    unittest.main()
