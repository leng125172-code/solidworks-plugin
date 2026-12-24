import unittest
from check_slots import check_labels


class SlotDisplay(unittest.TestCase):
    def test_missing_duplicate_or_pitch_instead_of_x(self):
        labels=[('80',162,30),('10',60,110),('贯穿',60,100),('8',341,31),
                ('0',85,190),('28',141,190),('52',189,190),('0',278,155),('25',278,105)]
        def check(rows):
            check_labels([(value,(x,y,x+2,y+3)) for value,x,y in rows])
        check(labels)
        for i,(value,x,y) in enumerate(labels):
            for bad in [[],[labels[i]]*2,[('24',x,y)],[('盲槽',x,y)]]:
                with self.subTest(removed=value,replacement=bad),self.assertRaises(ValueError):
                    check(labels[:i]+bad+labels[i+1:])
