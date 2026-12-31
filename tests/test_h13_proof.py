from copy import deepcopy
from hashlib import sha256
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from h13_proof import AXES, check, preview


class NativeH13(unittest.TestCase):
    def test_preview_bound_to_source_and_build(self):
        model_id, run, probe = "1"*32, "2"*32, "f"*64
        part=b"local synthetic fixture"
        digest=sha256(part).hexdigest()
        common=dict(revision="29.5.1", phase="done",status="passed",loaded=True,unloaded=True,
                    closed=True,beforeRegister=0,beforeUnload=0,beforeClose=0,loadCode=0,unloadCode=0,
                    closeMethod="SC_CLOSE",exitRequested=True,exitOk=True,exitCode=0,remaining=0,
                    errorReport=False,remainingPids=[],monitorPids=[],eventCheck="clear",
                    probeCleanup=True,inputPolicy="dedicated-win10")
        binding=dict(stage="passed",h13Bound="12",partHash=digest)
        model_trial=dict(binding,h13Hole10="48 0.0085 M10 6H 0 end=1",
                         h13Hole11="46 0.0085 M10 6H 0.012 end=0",
                         **{"axis"+k:v for k,v in AXES.items()})
        good=dict(common,mode="h13part",probeHash=probe,runId=run,
                  monitorsBefore=0,monitorCorePercent=.7,observationSeconds=10,detachedAt="observed",
                  trial=dict(binding,h13Views="7",entryPoint="SLDPRT",h13Discard="clean",
                             h13ViewBoxesMm="110,127,230,217/341,127,361,217/332.2,69.87,371.8,122.13"))
        with TemporaryDirectory() as tmp:
            src=Path(tmp)/("h13-"+model_id)
            src.mkdir()
            (src/"demo.SLDPRT").write_bytes(part)
            (src/"output.log").write_text(json.dumps(dict(common,mode="h13",runId=model_id,
                                                         probeHash="3"*64,trial=model_trial)))
            out=Path(tmp)/("h13part-"+run)
            out.mkdir()
            def verify(record):
                (out/"output.log").write_text(json.dumps(record))
                return preview(src,out,probe)
            self.assertEqual(verify(good)["scope"],"SLDPRT-preview-discard-only")
            split=dict(good["trial"],h13Views="3",h13Auxiliary="rear+ABC-discarded",
                       h13AxesSha256="1"*64,h13Dimensions="24/1/0",h13SectionA="a",h13SectionB="b",h13SectionC="c")
            self.assertEqual(verify(dict(good,trial=split))["scope"],"SLDPRT-preview-discard-only")
            reopened=dict(h13AuxiliaryReopen="rear+ABC-17",h13ReopenedSha256="2"*64)
            verify(dict(good,trial=dict(split,**reopened)))
            for bad in (dict(good["trial"],**reopened),dict(split,h13ReopenedSha256="2"*64),
                        dict(split,h13AuxiliaryReopen="rear+ABC-17"),
                        dict(split,**reopened,h13AxesSha256=None),
                        dict(split,**dict(reopened,h13AuxiliaryReopen="rear+ABC-16")),
                        dict(split,**dict(reopened,h13ReopenedSha256=None)),
                        dict(split,**dict(reopened,h13ReopenedSha256="z"*64))):
                with self.subTest(bad=bad), self.assertRaises(ValueError):
                    verify(dict(good,trial=bad))
            for field,value in (("h13Views","7"),("h13Auxiliary",""),("h13SectionA",""),
                                ("h13AxesSha256",""),("h13Dimensions","24/1/0/0/8/8/1")):
                with self.subTest(field=field),self.assertRaises(ValueError):
                    verify(dict(good,trial=dict(split,**{field:value})))
            for key,value in [('probeHash','e'*64),('observationSeconds',9),('monitorCorePercent',50),
                              ('recoveredController',True),('detachedAt',None),('monitorsBefore',False)]:
                with self.subTest(key=key),self.assertRaises(ValueError):
                    verify(dict(good,**{key:value}))
            for key,value in [('entryPoint','SLDDRW'),('h13Views','6'),('h13Discard','missing'),
                              ('h13Bound','11'),('partHash','a'*64),('h13ViewBoxesMm',None),
                              ('h13ViewBoxesMm','110,127,230,217/341,127,361,217/100,70,139.6,122.26'),
                              ('h13ViewBoxesMm','110,127,230,217/341,128,361,218/332,70,371.6,122.26'),
                              ('h13ViewBoxesMm','110,127,230,217/341,127,361,217/342,70,353,80'),
                              ('h13ViewBoxesMm','110,127,230,217/341,127,361,217/NaN,70,371.6,122.26')]:
                with self.subTest(key=key),self.assertRaises(ValueError):
                    verify(dict(good,trial=dict(good['trial'],**{key:value})))
            (src/"demo.SLDPRT").write_bytes(part+b"modified")
            with self.assertRaises(ValueError):
                verify(good)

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
