import math
import unittest

from check_h13_leaders import check_leaders
from h13_proof import AXES

BOXES='110,130,230,220/341,130,361,220/331.2,71.87,370.8,124.13'


def example():
    # Model coordinates projected onto A3. Unrelated solid lines should
    # neither stand in for a missing leader nor count as extra callouts.
    lines=[]
    for i, (key,shape) in enumerate(AXES.items()):
        x,y=map(float,key.split('_'))
        cx,cy=110+x,167-y
        r=float(shape.split()[1].split('>')[0])/2
        dx,dy=((-1 if x<60 else 1),(-.75 if i<8 else .75))
        k=r/math.hypot(dx,dy)
        lines.append(((cx+dx*k,cy+dy*k),(cx+dx*21,cy+dy*21)))
    return lines


class H13Leaders(unittest.TestCase):
    def test_one_shaft_per_rim(self):
        lines=example()
        self.assertEqual(check_leaders(lines+[((10,5),(410,5)),((15,20),(17,22))],BOXES),12)
        self.assertEqual(check_leaders([(b,a) for a,b in reversed(lines)],BOXES),12)
        for bad in ([],lines[1:],lines+[lines[0]], [((125,88),(80,88))]+lines[1:]):
            with self.assertRaisesRegex(ValueError,'H01'):
                check_leaders(bad,BOXES)

    def test_round_47_intersection(self):
        lines=example()
        lines[6]=((192.19,120.25),(273.86,100.36))
        lines[7]=((218.85,118.95),(265.51,82.90))
        with self.assertRaisesRegex(ValueError,'H07/H08: crossing'):
            check_leaders(lines,BOXES)


if __name__=='__main__':
    unittest.main()
