import unittest
from check_slots import check_labels


class SlotDisplay(unittest.TestCase):
    def test_missing_duplicate_or_pitch_instead_of_x(self):
        labels=[('80',246,190),('10',60,110),('贯穿',60,100),('8',341,31),
                ('0',85,190),('28',141,190),('52',189,190),('0',76,155),('25',76,105),('50',298,105)]
        def check(rows):
            check_labels([(value,(x,y,x+2,y+3)) for value,x,y in rows])
        check(labels)
        for i,(value,x,y) in enumerate(labels):
            for bad in [[],[labels[i]]*2,[('24',x,y)],[('盲槽',x,y)]]:
                with self.subTest(removed=value,replacement=bad),self.assertRaises(ValueError):
                    check(labels[:i]+bad+labels[i+1:])

    def test_geometry_and_leader(self):
        from check_slots import check_geometry
        rails=[[(x,85),(x,125)] for x in [156,176]]
        left=[(61,122),(111,89)]
        right=[(61,122),(210,86)]
        check_geometry(rails+[left],10)
        for lines,width in [(rails+[right],10),(rails+[left],12),(rails+[left,right],10),
                            (rails,10),(rails[:1]+[left],10)]:
            with self.subTest(lines=lines,width=width), self.assertRaises(ValueError):
                check_geometry(lines,width)

    def test_mixed_slot_evidence(self):
        import json
        from pathlib import Path
        from check_slots import verify
        report=Path(__file__).resolve().parents[1]/'reports'/'slotmix.log'
        data=json.loads(report.read_text(encoding='utf-8-sig'))
        verify(data,'slotmix')
        for key,value in [('axis1','0,15,35'),('axis1','0,15,35,35,50'),('leaderX','65'),('linkedSlot','10->10'),
                          ('slotRepeat','changed'),('slotHoles','1X<MOD-DIAM>6THRU')]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                verify({**data,'trial':{**data['trial'],key:value}},'slotmix')

    def test_frame_duplicate_layer(self):
        from check_mixed import check_gb_frame
        fields=[(s,(320+i*12,240,330+i*12,243)) for i,s in
                enumerate(('材质','重量','比例','“图样名称”','“图样代号”'))]
        check_gb_frame(fields)
        for entry in fields:
            s,(x,y,u,v)=entry
            for broken in [fields+[(s,(x+5,y+5,u+5,v+5))],[e for e in fields if e!=entry]]:
                with self.subTest(field=s), self.assertRaises(ValueError):
                    check_gb_frame(broken)
