"""No SOLIDWORKS or network needed. Synthetic paper coordinates in mm."""
from math import cos, dist, sin, tau
from unittest import TestCase
from unittest.mock import patch

import bm02_depth_pdf as pdf
from test_h13_callouts import depth, dia, word
from test_installed_h07 import A3, A4


def _arc(x,y,r,count):
    points = [(x+r*cos(i*tau/48),y+r*sin(i*tau/48)) for i in range(count+1)]
    return list(zip(points,points[1:]))


def _cut(scale=.5, direction=1):
    # Independent model endpoints, including the 118° drill tip.
    lines = [((0,0),(0,25)),((250,25),(250,0)),((0,0),(31.6,0)),((0,25),(31.6,25)),
             ((38.4,25),(250,25)),((38.4,0),(86.6,0)),((93.4,0),(250,0)),
             ((86,16),(94,16)),((86.6,20),(90,22.042926)),((90,22.042926),(93.4,20))]
    for x in (31,31.6,38.4,39):
        lines.append(((x,0),(x,25)))
    for x,d in ((86,16),(94,16),(86.6,20),(93.4,20)):
        lines.append(((x,0),(x,d)))
    for x in (1,3,104,106):
        lines.append(((x,25),(x+25,0)))
    def point(p):
        return 50+p[0]*scale,220+p[1]*scale*direction
    return [(point(a),point(b)) for a,b in lines]


def _sheet(scale=.5,direction=1):
    lines = []
    for left,right in ((100,225),(340,352.5)):
        corners = [(left,65),(right,65),(right,140),(left,140)]
        lines.extend(zip(corners,corners[1:]+corners[:1]))
    words = [word(161,40,'250'),word(345,40,'25'),word(352,264,'1:2'),
             word(80,208,'A-A'),word(42,220+24*scale*direction,'(2.96)')]
    words.extend(word(320+i*12,244,t) for i,t in enumerate(('材质','重量','比例','“图样名称”','“图样代号”')))
    for x in (0,35,90):
        px = 100+x/2
        lines.append(((px,130 if x else 140),(px,173)))
        words.append(word(px-1,176,str(x)))
    words.extend(word(253,140-y/2,str(y)) for y in (0,30,150))
    for cx,y in ((117.5,112),(145,90)):
        lines.extend(_arc(cx,125,1.7,48)+_arc(cx,125,2,36))
        fraction = 1.7/dist((cx,125),(75,y))
        lines.append(((cx+(75-cx)*fraction,125+(y-125)*fraction),(75,y)))
    lines.extend([((70,112),(75,112)),((20,90),(75,90))])
    lines.extend(depth(42,87.5)+dia(30,92.5)+depth(46,92.5))
    words.extend([word(71,109.5,'M8'),word(35,87.5,'M8'),word(46,87.5,'16'),
                  word(21,92.5,'底孔'),word(33,92.5,'6.80'),word(49,92.5,'20钻尖118°')])
    return lines+_cut(scale,direction),words


class DepthPDF(TestCase):
    def test_both_section_scales_and_opening_directions(self):
        for scale in (.5,1):
            for direction in (-1,1):
                lines,words = _sheet(scale,direction)
                pdf.check_vectors([(b,a) for a,b in reversed(lines)],words)
                pdf.check_vectors(lines,words[:-1]+[word(49,92.5,'20'),word(53,92.5,'钻尖118°')])

    def test_each_axial_edge_and_the_limit_are_required(self):
        lines,words = _sheet()
        cut = _cut()
        for i in (0,1,4,*range(7,18)):
            for wrong in ([],[cut[i],cut[i]]):
                altered = lines[:-len(cut)]+cut[:i]+wrong+cut[i+1:]
                with self.subTest(edge=i,count=len(wrong)),self.assertRaises(ValueError):
                    pdf.check_vectors(altered,words)
        before,after = lines[:-len(cut)]+cut[:7],cut[8:]
        pdf.check_vectors(before+[((93,228),(95,228)),((95,228),(97,228))]+after,words)
        for bad in ([((93,230),(97,230))],[((93,228),(94,228)),((95,228),(97,228))],
                    [((93.3,228),(96.7,228))],[cut[7],((93,226),(97,226))]):
            with self.subTest(limit=bad),self.assertRaisesRegex(ValueError,'termination'):
                pdf.check_vectors(before+bad+after,words)

    def test_pilot_depth_is_not_thread_depth_or_overall_depth(self):
        lines,words = _sheet()
        for i,text in ((-1,'16钻尖118°'),(-1,'20钻尖120°'),(-2,'8'),(-4,'20'),
                       (-5,'M8Z16'),(-6,'M8贯穿'),(-6,'M8X1.25'),(1,'15'),(3,'B-B'),(4,'(5)')):
            bad = words.copy()
            bad[i] = (text,bad[i][1])
            with self.subTest(word=i,text=text),self.assertRaises(ValueError):
                pdf.check_vectors(lines,bad)
        for symbol in (depth(42,87.5),dia(30,92.5),depth(46,92.5)):
            with self.assertRaises(ValueError):
                pdf.check_vectors([line for line in lines if line!=symbol[-1]],words)
        with self.assertRaisesRegex(ValueError,'hatching'):
            pdf.check_vectors(lines[:-4],words)
        with self.assertRaisesRegex(ValueError,'axial section'):
            pdf.check_vectors(lines+_cut(),words)
        with self.assertRaisesRegex(ValueError,'118° flank'):
            pdf.check_vectors([((a,(95,231.5)) if b==(95,231.021463) else (a,b)) for a,b in lines],words)

    def test_leaders_arcs_and_ordinate_witnesses(self):
        lines,words = _sheet()
        for i in (8,9,10):
            for bad in (lines[:i]+lines[i+1:],lines+[lines[i]]):
                with self.subTest(witness=i),self.assertRaisesRegex(ValueError,'witness'):
                    pdf.check_vectors(bad,words)
        # Extend the X35 witness to cross the X90 blind leader.
        with self.assertRaisesRegex(ValueError,'crosses X35'):
            pdf.check_vectors(lines[:9]+[((117.5,100),(117.5,173))]+lines[10:],words)
        for x,y in ((117.5,112),(145,90)):
            leader, = [line for line in lines if line[1]==(75,y) and line[0][0]>100]
            for bad in (lines+[leader],[line for line in lines if line!=leader],
                        [line for line in lines if line not in _arc(x,125,2,36)]):
                with self.assertRaises(ValueError):
                    pdf.check_vectors(bad,words)

    def test_reuse_exact_pdf_bytes_and_reject_wrong_sheet(self):
        raw = b'original PDF bytes'
        lines,words = _sheet()
        with patch.object(pdf.subprocess,'check_output',side_effect=[A3.encode(),b'not parsed']) as run, \
                patch.object(pdf,'segments',return_value=lines),patch.object(pdf,'pdf_words',return_value=words) as read:
            self.assertIsNone(pdf.check_depth_pdf(raw))
            self.assertEqual([c.kwargs['input'] for c in run.call_args_list],[raw,raw])
            read.assert_called_once_with(raw)
        with patch.object(pdf.subprocess,'check_output',return_value=A4.encode()),self.assertRaises(ValueError):
            pdf.check_depth_pdf(raw)
