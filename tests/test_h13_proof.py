from copy import deepcopy
import unittest
from h13_proof import AXES, check


class NativeH13(unittest.TestCase):
    def test_model_boundaries(self):
        run, digest = "a"*32, "b"*64
        trial = dict(stage="passed", h13Bound="12", partHash=digest,
                     h13Hole10="48 0.0085 M10 6H 0 end=1",
                     h13Hole11="46 0.0085 M10 6H 0.012 end=0")
        trial.update({"axis"+k:v for k,v in AXES.items()})
        good = dict(mode="h13", revision="29.5.1", runId=run, phase="done",
                    status="passed", loaded=True, unloaded=True, closed=True,
                    beforeRegister=0, beforeUnload=0, beforeClose=0, loadCode=0,
                    unloadCode=0, inputChanged=False, closeMethod="SC_CLOSE",
                    exitRequested=True, exitOk=True, exitCode=0, remaining=0,
                    errorReport=False, remainingPids=[], monitorPids=[],
                    eventCheck="clear", probeCleanup=True, probeHash="c"*64, trial=trial)
        check(good,run,digest)
        dedicated=dict(good,inputPolicy="dedicated-win10")
        with self.assertRaises(ValueError):
            check(dedicated,run,digest)
        del dedicated["inputChanged"]
        check(dedicated,run,digest)
        with self.assertRaises(ValueError):
            check(dict(dedicated,inputPolicy="unknown"),run,digest)
        for key,value in (("mode","h13part"),("remaining",False),("runId","d"*32),
                          ("timeout",True),("monitorPids",[1]),("revision","29.5.0")):
            with self.subTest(key=key), self.assertRaises(ValueError):
                check(dict(good,**{key:value}),run,digest)
        for key,value in (("axis0_0","extra"),("axis45_15","Straight 10>10@20"),
                          ("partHash","c"*64),("h13Bound",12),
                          ("h13Hole10","48 0.0085 M10 6H 0 end=0"),
                          ("h13Hole11","46 0.0085 M10 6H 0.016 end=0")):
            bad=deepcopy(good)
            bad["trial"][key]=value
            with self.subTest(key=key), self.assertRaises(ValueError):
                check(bad,run,digest)
