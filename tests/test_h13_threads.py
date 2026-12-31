import unittest

from h13_threads import check_threads
from test_h13_callouts import depth, dia, word


class LegacyPrintedThreadRows(unittest.TestCase):
    def setUp(self):
        self.leaders = {'H10': ((150,151),(80,130)), 'H11': ((189,151),(269,128))}
        self.lines = [((41,130),(80,130)), ((269,128),(321,128))]
        def row(x,y,text):
            return [(word,(x+5*i,y-2,x+5*i+4,y+2)) for i,word in enumerate(text.split())]
        self.words = (row(42,128,'M10X1.5 - 6H 完全贯穿') + row(43,133,'底孔 8.50 完全贯穿') +
                      row(271,126,'M10×1.5 – 6H 12') + row(271,131,'底孔 8.5 16 钻尖118°'))

    def test_native_rows(self):
        check_threads(self.leaders, self.lines, list(reversed(self.words)),thread_format='legacy')
        check_threads(self.leaders, [(b,a) for a,b in self.lines], self.words,thread_format='legacy')

    def test_legacy_format_is_never_a_fallback(self):
        with self.assertRaisesRegex(ValueError,'H10'):
            check_threads(self.leaders,self.lines,self.words)
        for bad in ('auto',None,True):
            with self.assertRaisesRegex(ValueError,'format'):
                check_threads(self.leaders,self.lines,self.words,thread_format=bad)

    def test_wrong_or_disconnected(self):
        for index,wrong in [(0,'M12X1.5'),(2,'6G'),(4,''),(5,'8.51'),(6,'12'),
                            (10,'16'),(13,'12'),(14,'钻尖120°')]:
            changed=self.words.copy()
            changed[index]=(wrong,changed[index][1])
            with self.subTest(index=index),self.assertRaises(ValueError):
                check_threads(self.leaders,self.lines,changed,thread_format='legacy')
        for lines in (self.lines[:1], self.lines*2, [((41,130),(79,130)),self.lines[1]]):
            with self.assertRaisesRegex(ValueError,'shelf'):
                check_threads(self.leaders,lines,self.words,thread_format='legacy')

    def test_round_49_pilot_above_thread(self):
        swapped=[(word,(x0,260-y1,x1,260-y0)) if x0<80 else (word,(x0,y0,x1,y1))
                 for word,(x0,y0,x1,y1) in self.words]
        with self.assertRaisesRegex(ValueError,'H10 thread above'):
            check_threads(self.leaders,self.lines,swapped,thread_format='legacy')


class P0PrintedThreadRows(unittest.TestCase):
    def setUp(self):
        self.leaders={'H10':((150,151),(80,130)), 'H11':((189,151),(269,128))}
        self.lines=[((73,130),(80,130)),((269,128),(322,128))]
        self.lines+=depth(285,125.5)+dia(281,130.5)+depth(297,130.5)
        self.words=[word(74,127.5,'M10'),word(278,125.5,'M10'),word(288,125.5,'12'),
                    word(271,130.5,'底孔'),word(285,130.5,'8.50'),word(301,130.5,'16'),
                    word(305,130.5,'钻尖118°')]

    def test_short_through_and_two_blind_depths(self):
        check_threads(self.leaders,self.lines,list(reversed(self.words)))
        check_threads(self.leaders,[(b,a) for a,b in self.lines],self.words,thread_format='p0')
        with self.assertRaises(ValueError):
            check_threads(self.leaders,self.lines,self.words,thread_format='legacy')

    def test_wrong_extent_pilot_or_diameter(self):
        for i,value in ((0,'M10贯穿'),(0,'M10×1.5'),(0,'M10-6H'),(0,'M10深12'),
                        (1,'M10X1.5-6H'),(2,'16'),(3,''),(4,'8.5'),(4,'8.51'),
                        (5,'12'),(6,'钻尖120°')):
            words=self.words.copy()
            words[i]=(value,words[i][1])
            with self.subTest(i=i,value=value),self.assertRaises(ValueError):
                check_threads(self.leaders,self.lines,words)
        for extra in (word(74,132.5,'底孔'),word(75,127.5,'12'),word(303,125.5,'贯穿')):
            with self.assertRaises(ValueError):
                check_threads(self.leaders,self.lines,self.words+[extra])

    def test_missing_symbols_and_shelves(self):
        for i in (0,1,2,6,-1):
            with self.subTest(i=i),self.assertRaises(ValueError):
                check_threads(self.leaders,self.lines[:i]+(self.lines[i+1:] if i>=0 else []),self.words)
        with self.assertRaisesRegex(ValueError,'shelf'):
            check_threads(self.leaders,self.lines+[self.lines[0]],self.words)
