from collections import Counter
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import cairo
from h13_proof import AXES
import h13_pilot as h


class PilotTest(unittest.TestCase):
    def setUp(self):
        rims = [key.replace("_", ",")+","+value.split(" ")[1].split(">")[0]
                for key, value in AXES.items()]
        self.trial = dict(h13Views="3", h13ViewBoxesMm="110,130,230,220",
                          h13PilotCounts="1->0", h13PilotVisibility="0->3 lines=0 text=2 issues=1",
                          h13CalloutRims="/".join(rims+[h.PILOT]),
                          h13PilotSha256="a"*64, h13PreviewSha256="b"*64,
                          h13PilotLines="... -> ")
        # Run 42 projected H05 shaft, shelf, diameter and triangle (paper mm).
        e, p, a, b = (69.15, 121.38), (121.45, 121.98), (117.36, 121.41), (117.36, 122.44)
        self.pilot = [(e, p), ((52.37, 121.38), e), (p, (128.43, 122.05)), (a, p), (b, p), (a, b)]
        self.rear = ((73.14, 115.38), (118.49, 121.17))
        self.base = Counter(self.pilot+[self.rear])

    def test_match_pilot_independent_of_rear(self):
        self.assertEqual(Counter(h.pilot_parts(self.trial, self.base)), Counter(self.pilot))
        with self.assertRaises(ValueError):
            h.pilot_parts(self.trial, self.base-Counter([self.pilot[-1]]))

    def raster(self, edges, extra=False, residual=False):
        surface = cairo.ImageSurface(cairo.FORMAT_RGB24, 1300, 1300)
        c = cairo.Context(surface)
        c.set_source_rgb(1,1,1)
        c.paint()
        c.scale(10,10)
        c.set_source_rgb(0,0,0)
        c.set_line_width(.18)
        for p,q in edges:
            c.move_to(*p)
            c.line_to(*q)
        c.stroke()
        if self.pilot[3] in edges or residual:
            for point in set(p for edge in self.pilot[3:] for p in edge):
                c.line_to(*point)
            c.fill()
        if extra:
            c.rectangle(1, 1, .1, .1)
            c.fill()
        surface.flush()
        return surface

    def test_scoped_visual_delta(self):
        def delta(remove, **opts):
            return h.visual_change(self.raster(self.base), self.raster(self.base-Counter(remove), **opts),
                                   remove, self.pilot[3:])
        self.assertEqual(delta([]), "unchanged")
        self.assertEqual(delta(self.pilot), "pilot-only")
        self.assertEqual(h.visual_change(self.raster(self.base), self.raster([self.rear,self.pilot[0]]),
                                         self.pilot, self.pilot[3:]), "unexpected-change")
        for opts in ({"extra":True}, {"residual":True}):
            self.assertEqual(delta(self.pilot, **opts), "unexpected-change")

    @patch("h13_pilot.leader_issues", return_value=[])
    @patch("h13_pilot.words", return_value=[("贯穿", (0,0,1,1))])
    @patch("h13_pilot.geometry")
    def test_reject_unrelated_changes(self, geometry, words, issues):
        def check(lines, hidden=None):
            geometry.side_effect=[(self.base,Counter()), (lines,hidden or Counter())]
            self.assertEqual(h.classify(self.trial,"before","after"), "unexpected-change")
        kept=Counter([self.rear])
        check(Counter())
        check(kept+Counter([self.rear]))
        check(kept, Counter([self.rear]))
        check(self.base-Counter(self.pilot[:3]))
        words.side_effect=[[("贯穿",(0,0,1,1))], [("贯穿",(0,1,1,2))]]
        check(kept)

    @patch("h13_pilot.bind")
    def test_missing_association_or_tampered_variant(self, bind):
        with TemporaryDirectory() as folder:
            run = Path(folder)
            for key in ("h13PilotSha256","h13PilotCounts","h13PilotLines","h13CalloutRims"):
                bind.return_value = {}, dict(self.trial, **{key:""})
                with self.assertRaisesRegex(ValueError, "paired"):
                    h.compare(None, run, "probe")
            bind.return_value = {}, self.trial
            for contents in (None,b"tampered"):
                if contents:
                    (run/h.VARIANT).write_bytes(contents)
                with self.assertRaisesRegex(ValueError, "digest"):
                    h.compare(None, run, "probe")
            bind.assert_called_with(None, run, "probe", False)


if __name__=="__main__":
    unittest.main()
