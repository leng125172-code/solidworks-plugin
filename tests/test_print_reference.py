"""Read the actual exported proof with Poppler, without a CAD connection."""
import math
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
import unittest
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
PDF = ROOT/'docs/PrintReference.pdf'
MM = 72/25.4
# Independent fixture expectations. Coordinates are from the plate's lower left.
ORDINATES = [
    ([0,20,25,30,35,40,45,80], [0,20,25,30,35,40,45,50]),
    ([0,13,30,50,67,80], [0,12,38,50]),
    ([0,15,27,40,80], [0,15,35,50]),
    ([0,15,27,55,70,80], [0,15,35,50]),
]


def sheet_words(page):
    for word in page.findall('.//{*}word'):
        a,b,c,d=(float(word.get(k))/MM for k in ('xMin','yMin','xMax','yMax'))
        yield word.text,(a+c)/2,(b+d)/2


def reference_axes(page):
    words=list(sheet_words(page))
    xs=sorted((x,int(t)) for t,x,y in words if 145<y<149 and 40<x<128 and t.isdigit())
    ys=sorted((-y,int(t)) for t,x,y in words if 143<x<147 and 66<y<131 and t.isdigit())
    for labels in (xs,ys):
        if any(b-a<6.8 for (a,_),(b,_) in zip(labels,labels[1:])):
            raise ValueError('crowded ordinate labels')
    return [n for _,n in xs],[n for _,n in ys]


class PrintProof(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.pages=ET.fromstring(subprocess.check_output(
            ['pdftotext','-bbox',str(PDF),'-'])).findall('.//{*}page')
        cls.text=[''.join(page.split()) for page in subprocess.check_output(
            ['pdftotext','-raw',str(PDF),'-']).decode().split('\f') if page.strip()]

    def test_format_and_corners(self):
        self.assertEqual(len(self.pages),5)
        for i,page in enumerate(self.pages):
            self.assertAlmostEqual(float(page.get('width'))/MM,420 if i==4 else 210,places=2)
            self.assertAlmostEqual(float(page.get('height'))/MM,297,places=2)
            code='REF-05-R2' if i==4 else f'REF-0{i+1}-R1'
            labels=[(x,y) for t,x,y in sheet_words(page) if t==code]
            self.assertEqual(len(labels),2)
            for pos,expected in zip(sorted(labels),[(52.5,17),(379.5 if i==4 else 169.5,265)]):
                self.assertLess(math.dist(pos,expected),1.5)
            for token in ['待复核样张','禁止投产','切削加工允许偏差表','其余','3.2','技术要求','1:1']:
                self.assertIn(token,self.text[i])

    def test_ordered_coordinates_and_spacing(self):
        for i,expected in enumerate(ORDINATES):
            self.assertEqual(reference_axes(self.pages[i]),expected)

    def test_overlap_rejected(self):
        from copy import deepcopy
        page=deepcopy(self.pages[0])
        words=page.findall('.//{*}word')
        def y_label(n):
            return next(w for w in words if w.text==n and 142<float(w.get('xMin'))/MM<145)
        for k in ('yMin','yMax'):
            y_label('45').set(k,y_label('50').get(k))
        with self.assertRaises(ValueError):
            reference_axes(page)

    def test_no_extra_insets(self):
        for page in self.text[:4]:
            for extra in ('斜排小孔局部','相邻孔中心增量','上排孔轴截面','上侧为正面','腰形槽均贯穿','圆心距','总长'):
                self.assertNotIn(extra,page)

    def test_slot_widths_and_sections(self):
        widths=sorted((x,y,t) for t,x,y in sheet_words(self.pages[3])
                      if 44<y<62 and t in ('10','8'))
        self.assertEqual([t for _,_,t in widths],['10','10','8'])
        for (x,y,_),center in zip(widths,[72,100,115]):
            self.assertAlmostEqual(x,center,delta=.6)
        self.assertAlmostEqual(widths[1][1]-widths[2][1],10,delta=.6)
    def test_h13_company_layout(self):
        words=list(sheet_words(self.pages[4]))
        xs=sorted((x,int(t)) for t,x,y in words if 193<y<199 and t.isdigit())
        ys=sorted((-y,int(t)) for t,x,y in words if 328<x<334 and 78<y<172 and t.isdigit())
        self.assertEqual([t for x,t in xs],[0,15,45,75,105,120])
        self.assertEqual([t for y,t in ys],[0,15,45,75,90])
        for x,n in xs:
            self.assertAlmostEqual(x,110+n,delta=1)
        for y,n in ys:
            self.assertAlmostEqual(y,n-170,delta=1)
        self.assertTrue(any(t=='20' and 348<x<354 and 59<y<64 for t,x,y in words))
        self.assertTrue(any(t=='轴测' and x>360 and 190<y<225 for t,x,y in words))
        self.assertNotIn('孔号',self.text[4])
        self.assertNotRegex(self.text[4],r'H(?:0[1-9]|1[0-2])')

    def test_feature_labels(self):
        required=[['6×Ø3贯穿','Ø5贯穿','轴测4:5'],['2×Ø4贯穿','反面沉孔Ø8深3','沉孔Ø8深4','沉孔Ø10深3','Ø4平底深3'],
                  ['2×Ø6贯穿'],
                  ['2×Ø6贯穿'],
                  ['Ø8H7销孔贯穿','反面沉孔Ø13深5','M10×1.5–6H贯穿','M10×1.5–6H深12',
                   '底孔Ø8.5深16/118°','Ø15深4，Ø10深10','锥度1:10','Ø14深4，锥肩90°',
                   'Ø8深14，钻尖118°','正面沉孔Ø13深5','沉头Ø14×90°','Ø10深12平底','轴测2:5']]
        for i,tokens in enumerate(required):
            if 1 <= i <= 3:
                self.assertIn('轴测3:4',self.text[i])
            for token in tokens:
                self.assertIn(token,self.text[i])
        self.assertEqual(self.text[4].count('Ø7贯穿'),3)

    def test_print_jobs_match_master(self):
        from print_reference import split
        def raster(file, n):
            return subprocess.check_output(['pdftoppm','-gray','-singlefile','-r','100',
                                            '-f',str(n),'-l',str(n),str(file)])
        with TemporaryDirectory() as tmp:
            split(PDF,Path(tmp))
            for paper,expected in [('A4',[1,2,3,4]),('A3',[5])]:
                file=Path(tmp)/(paper+'.pdf')
                pages=ET.fromstring(subprocess.check_output(
                    ['pdftotext','-bbox',str(file),'-'])).findall('.//{*}page')
                self.assertEqual(len(pages),len(expected))
                for n,original in enumerate(expected,1):
                    self.assertTrue(raster(file,n)==raster(PDF,original),(paper,n))

    def test_printed_outlines(self):
        # Sample a 0.7 mm strip along each expected visible edge at 10 pixels/mm.
        for i in range(5):
            page=str(i+1)
            raw=subprocess.check_output(['pdftoppm','-gray','-singlefile','-f',page,'-l',page,
                                         '-r','254',str(PDF)])
            magic,sz,peak,data=raw.split(b'\n',3)
            w,h=map(int,sz.split())
            self.assertEqual((magic,peak,len(data)),(b'P5',b'255',w*h))
            if i<4:
                # Reference A4 sheets have no explanatory drawings or tables
                # between the X ordinates and the template's technical notes.
                self.assertTrue(all(data[y*w+160:y*w+1250]==b'\xff'*1090
                                    for y in range(1520,1940)),page)
            if i==4:
                # Verify all twelve leaders on the rendered sheet, from
                # the landing to the intended hole, independently of text.
                ends=[(104,55),(151,45),(188,45),(241,55),
                      (86,116),(86,100),(264,102),(264,116),
                      (86,161),(86,134),(264,132),(264,163)]
                def ink(x,y):
                    k=round(y*10)*w+round(x*10)
                    return min(min(data[k+i*w-2:k+i*w+3]) for i in range(-2,3))<128
                for hole,(x,y) in enumerate(ends):
                    u,v=125+30*(hole%4),95+30*(hole//4)
                    dist=math.hypot(u-x,v-y)
                    for step in range(int(dist-8)):
                        self.assertTrue(ink(x+(u-x)*step/dist,y+(v-y)*step/dist),hole+1)
                # The rear counterbore has a broken outer rim, the front one a solid rim.
                def rim(x,y):
                    return sum(ink(x+6.5*math.cos(j*.05),y+6.5*math.sin(j*.05)) for j in range(125))
                self.assertGreater(rim(215,95),119)
                self.assertTrue(55<rim(125,125)<117)
                self.assertTrue(any(ink(x,201) for x in range(332,373)))
            boxes=[(110,80,120,90),(341,80,20,90)] if i==4 else [(45,77,80,50),(171,77,8,50)]
            for left,top,width,height in boxes:
                for x in (left,left+width):
                    for y in range(top+1,top+height):
                        k=y*10*w+x*10
                        self.assertLess(min(data[k-3:k+4]),100,(page,x,y))
                for y in (top,top+height):
                    for x in range(left+1,left+width):
                        k=y*10*w+x*10
                        self.assertLess(min(data[k+offset*w] for offset in range(-3,4)),100,(page,x,y))


if __name__=='__main__':
    unittest.main()
