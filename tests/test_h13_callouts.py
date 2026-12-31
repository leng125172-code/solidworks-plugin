from math import cos, sin, tau
import unittest

from h13_callouts import check_rows, check_all, glyphs


def dia(x,y):
    circle=[(x+1.38*cos(i*tau/48),y+1.38*sin(i*tau/48)) for i in range(48)]
    circle.append(circle[0])
    return [((x-.8,y+1.97),(x+.8,y-1.97)),*zip(circle,circle[1:])]


def depth(x,y):
    tip=(x,y+1.58)
    return [((x-1.58,y-1.58),(x+1.58,y-1.58)),((x,y-1.58),tip),
            ((x-1.18,y-.3),tip),((x+1.18,y-.3),tip)]


def shoulder(x,y):
    return [((x,y-1.58),(x,y+1.58)),((x,y+1.58),(x+6.32,y+1.58)),
            ((x+6.32,y-1.58),(x+6.32,y+1.58))]


def word(x,y,t):
    return t,(x,y-1.5,x+2,y+1.5)


class PrintedHoles(unittest.TestCase):
    def test_incomplete_or_unpaired_diameter(self):
        symbol=dia(5,8)
        for invalid in (symbol[:-1],symbol[1:],symbol+symbol[1:2],symbol+dia(15,8)[1:]):
            with self.assertRaises(ValueError):
                glyphs(invalid,'H07')

    def test_separate_strokes_and_ambiguity(self):
        for strokes,symbol in [(depth(5,8),'Z'),(shoulder(1,8),'U'),(dia(5,8),'D'),
                               ([((2,2),(5.16,5.16)),((5.16,5.16),(8.32,2))],'V')]:
            self.assertEqual(glyphs([(b,a) for a,b in reversed(strokes)],'site')[0][1],symbol)
            for bad in (strokes+strokes,strokes[:1],strokes[:-8] if symbol=='D' else strokes[1:]):
                with self.assertRaises(ValueError):
                    glyphs(bad,'site')
        with self.assertRaises(ValueError):
            check_all({},[],[])

    def test_stepped_third_row_and_neighbour(self):
        lines=[((0,0),(32,0))]+dia(4,-2.5)+dia(4,2.5)+depth(13,2.5)
        lines+=shoulder(1,7.5)+dia(11,7.5)+depth(20,7.5)
        words=[word(6,-2.5,'6贯穿'),word(6,2.5,'10'),word(16,2.5,'10'),
               word(14,7.5,'15'),word(23,7.5,'4'),word(2,12,'锥孔')]
        check_rows('H07',(0,0),lines,words)
        for idx,bad in [(0,'6盲孔'),(1,'15'),(2,'4'),(3,'10'),(4,'5')]:
            copy=words.copy()
            copy[idx]=(bad,copy[idx][1])
            with self.assertRaisesRegex(ValueError,'H07'):
                check_rows('H07',(0,0),lines,copy)
        with self.assertRaises(ValueError):
            check_rows('H07',(0,0),lines[:-1],words)

    def test_taper_and_conical_shoulder(self):
        shelf=[((0,0),(53,0))]
        taper=shelf+dia(10,-2.5)+dia(23,-2.5)
        labels=[word(1,-2.5,'锥孔'),word(13,-2.5,'10/'),word(26,-2.5,'8贯穿'),word(6,2.5,'锥度1:10')]
        check_rows('H08',(53,0),taper,labels)
        with self.assertRaises(ValueError):
            check_rows('H08',(53,0),taper,labels[:-1]+[word(6,2.5,'锥度1:20')])
        cut=shelf+dia(5,-2.5)+depth(12,-2.5)+shoulder(1,2.5)+dia(11,2.5)+depth(20,2.5)
        labels=[word(8,-2.5,'8'),word(15,-2.5,'14'),word(14,2.5,'14'),word(23,2.5,'4'),
                word(27,2.5,'锥肩90°'),word(40,2.5,'钻尖118°')]
        check_rows('H12',(0,0),cut,labels)
        with self.assertRaises(ValueError):
            check_rows('H12',(0,0),cut,labels[:-2]+[word(27,2.5,'锥肩118°钻尖90°')])

    def test_reverse_side_and_pin_are_not_interchangeable(self):
        shelf=[((0,0),(40,0))]
        top=dia(7,-2.5)
        lines=shelf+top+shoulder(8,2.5)+dia(18,2.5)+depth(28,2.5)
        labels=[word(9,-2.5,'7贯穿'),word(20,2.5,'13'),word(30,2.5,'5')]
        check_rows('H04',(0,0),lines,labels)
        with self.assertRaises(ValueError):
            check_rows('H05',(0,0),lines,labels)
        check_rows('H05',(0,0),lines,labels+[word(1,2.5,'反面')])
        with self.assertRaises(ValueError):
            check_rows('H09',(0,0),shelf+top,[word(9,-2.5,'8贯穿')])
        with self.assertRaises(ValueError):
            check_rows('H01',(0,0),shelf,[word(1,-2.5,'D8贯穿')])

    def test_through_tap_has_only_the_designation(self):
        shelf=[((0,0),(38,0))]
        designation=[word(2,-2.5,'M10')]
        check_rows('H10',(0,0),shelf,designation)
        for extras in (depth(9,-2.5),dia(13,2.5),depth(9,2.5)):
            with self.assertRaises(ValueError):
                check_rows('H10',(0,0),shelf+extras,designation)
        for extra in (word(1,2.5,'底孔8.50贯穿'),word(8,-2.5,'×1.5'),word(8,-2.5,'-6H')):
            with self.assertRaises(ValueError):
                check_rows('H10',(0,0),shelf,designation+[extra])
        archived=[word(2,-2.5,'M10×1.5–6H完全贯穿'),word(1,2.5,'底孔'),word(14,2.5,'8.50贯穿')]
        lines=shelf+dia(10,2.5)
        check_rows('H10',(0,0),lines,archived,thread_format='legacy')
        with self.assertRaises(ValueError):
            check_rows('H10',(0,0),lines,archived)

    def test_blind_tap_native_depth_diameter_and_legacy_are_distinct(self):
        shelf=[((0,0),(52,0))]
        words=[word(2,-2.5,'M10'),word(26,-2.5,'12'),word(2,2.5,'底孔'),
               word(14,2.5,'8.50'),word(27,2.5,'16钻尖118°')]
        lines=shelf+depth(23,-2.5)+dia(10,2.5)+depth(24,2.5)
        check_rows('H11',(0,0),lines,words)
        archived=[word(2,-2.5,'M10X1.5-6H')]+words[1:]
        check_rows('H11',(0,0),lines,archived,thread_format='legacy')
        for fmt,labels in [('p0',archived),('legacy',words),('auto',words)]:
            with self.assertRaises(ValueError):
                check_rows('H11',(0,0),lines,labels,thread_format=fmt)
        for bad in (lines[0:1]+lines[5:],shelf+depth(23,-2.5)+depth(24,2.5),
                    lines[:-4],lines+depth(30,2.5)):
            with self.assertRaises(ValueError):
                check_rows('H11',(0,0),bad,words)
        with self.assertRaisesRegex(ValueError,'vector'):
            check_rows('H11',(0,0),shelf,[word(2,-2.5,'M10Z12'),word(2,2.5,'底孔D8.50Z16钻尖118°')])
