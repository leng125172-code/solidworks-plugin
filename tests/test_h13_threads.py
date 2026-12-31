import unittest

from h13_threads import check_threads


class PrintedThreadRows(unittest.TestCase):
    def setUp(self):
        self.leaders = {'H10': ((150,151),(80,130)), 'H11': ((189,151),(269,128))}
        self.lines = [((41,130),(80,130)), ((269,128),(321,128))]
        def row(x,y,text):
            return [(word,(x+5*i,y-2,x+5*i+4,y+2)) for i,word in enumerate(text.split())]
        self.words = (row(42,128,'M10X1.5 - 6H 完全贯穿') + row(43,133,'底孔 8.50 完全贯穿') +
                      row(271,126,'M10×1.5 – 6H 12') + row(271,131,'底孔 8.5 16 钻尖118°'))

    def test_native_rows(self):
        check_threads(self.leaders, self.lines, list(reversed(self.words)))
        check_threads(self.leaders, [(b,a) for a,b in self.lines], self.words)

    def test_wrong_or_disconnected(self):
        for index,wrong in [(0,'M12X1.5'),(2,'6G'),(4,''),(5,'8.51'),(6,'12'),
                            (10,'16'),(13,'12'),(14,'钻尖120°')]:
            changed=self.words.copy()
            changed[index]=(wrong,changed[index][1])
            with self.subTest(index=index),self.assertRaises(ValueError):
                check_threads(self.leaders,self.lines,changed)
        for lines in (self.lines[:1], self.lines*2, [((41,130),(79,130)),self.lines[1]]):
            with self.assertRaisesRegex(ValueError,'shelf'):
                check_threads(self.leaders,lines,self.words)

    def test_round_49_pilot_above_thread(self):
        swapped=[(word,(x0,260-y1,x1,260-y0)) if x0<80 else (word,(x0,y0,x1,y1))
                 for word,(x0,y0,x1,y1) in self.words]
        with self.assertRaisesRegex(ValueError,'H10 thread above'):
            check_threads(self.leaders,self.lines,swapped)
