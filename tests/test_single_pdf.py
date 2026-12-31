"""Synthetic PDF primitives for the two isolated H13 bore cases."""
import unittest

from check_single_pdf import check_single_callout
from test_h13_callouts import depth, dia, shoulder, word


def fixture(index,scale=1):
    left,bottom=20,160
    right,top=left+120*scale,bottom-90*scale
    corners=[(left,top),(right,top),(right,bottom),(left,bottom)]
    lines=list(zip(corners,corners[1:]+corners[:1]))
    cy,r=(45,5) if index==8 else (15,7)
    cx,cy=left+105*scale,bottom-cy*scale
    x,y=cx+24,cy+18
    lines.extend([((cx+.8*r*scale,cy+.6*r*scale),(x,y)),((x,y),(x+60,y))])
    up,down=y-2.5,y+2.5
    if index==8:
        lines+=dia(x+10,up)+dia(x+23,up)
        words=[word(x+1,up,'锥孔'),word(x+13,up,'10/'),word(x+26,up,'8贯穿'),
               word(x+6,down,'锥度1:10')]
    else:
        lines+=dia(x+5,up)+depth(x+12,up)+shoulder(x+1,down)+dia(x+11,down)+depth(x+20,down)
        words=[word(x+8,up,'8'),word(x+15,up,'14'),word(x+14,down,'14'),word(x+23,down,'4'),
               word(x+27,down,'锥肩90°'),word(x+40,down,'钻尖118°')]
    return lines,words


class SingleBorePDF(unittest.TestCase):
    def test_front_scale_and_direction(self):
        for index in (8,12):
            for scale in (.5,1,1.5):
                lines,words=fixture(index,scale)
                check_single_callout([(b,a) for a,b in reversed(lines)],words,index)
                with self.assertRaises(ValueError):
                    check_single_callout(lines,words,20-index)
        with self.assertRaises(ValueError):
            check_single_callout(*fixture(8),7)

    def test_no_section_duplicate_or_lost_symbols(self):
        for index in (8,12):
            lines,words=fixture(index)
            for invalid in (words*2,words+[word(3,2,'A'),word(6,2,'–'),word(9,2,'A')],
                            words+[word(4,5,'剖视')]):
                with self.assertRaises(ValueError):
                    check_single_callout(lines,invalid,index)
            for i in (0,4,5,6,-1):
                with self.subTest(index=index,missing=i),self.assertRaises(ValueError):
                    check_single_callout(lines[:i]+(lines[i+1:] if i>=0 else []),words,index)
            with self.assertRaises(ValueError):
                check_single_callout(lines+[lines[4]],words,index)

    def test_wrong_rim_or_nonradial_shaft(self):
        for index in (8,12):
            lines,words=fixture(index)
            tip,elbow=lines[4]
            wrong_rim=(125+.8*4,160-(45 if index==8 else 15)+.6*4)
            for a,b in [(wrong_rim,elbow),(tip,(elbow[0],elbow[1]+5))]:
                with self.assertRaisesRegex(ValueError,'exterior leader'):
                    check_single_callout(lines[:4]+[(a,b)]+lines[5:],words,index)

    def test_value_and_direction_substitutions(self):
        for index,changes in [(8,{1:'8/',2:'10贯穿',3:'锥度1:20'}),
                              (12,{0:'10',1:'4',2:'8',3:'14',4:'锥肩118°',5:'钻尖90°'})]:
            lines,words=fixture(index)
            for i,value in changes.items():
                altered=words.copy()
                altered[i]=(value,words[i][1])
                with self.subTest(index=index,value=value),self.assertRaisesRegex(ValueError,'printed row'):
                    check_single_callout(lines,altered,index)
