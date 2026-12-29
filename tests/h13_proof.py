"""Validate one native H13 model run. No drawing acceptance is inferred."""
from hashlib import sha256
import json
from pathlib import Path
import re
import sys

AXES = {
    "15_75":"Straight 8>8@20", "45_75":"Straight 10>10@12",
    "75_75":"Straight 8>8@12", "105_75":"Counterbore 13>13@5/7>7@20",
    "15_45":"Counterbore 13>13@5/7>7@20", "45_45":"Countersink 14>7@3.5/7>7@20",
    "75_45":"Stepped 15>15@4/10>10@10/6>6@20", "105_45":"Taper 10>8@20",
    "15_15":"Straight 8>8@20", "45_15":"Straight 8.5>8.5@20",
    "75_15":"Straight 8.5>8.5@16", "105_15":"ConicalShoulder 14>14@4/14>8@7/8>8@14",
}


def check(report, run, part_hash):
    if not (report.get('inputChanged') is False and 'inputPolicy' not in report or
            report.get('inputPolicy') == 'dedicated-win10' and 'inputChanged' not in report):
        raise ValueError('input policy')
    expected = dict(mode="h13", revision="29.5.1", runId=run, phase="done",
                    status="passed", loaded=True, unloaded=True, closed=True,
                    beforeRegister=0, beforeUnload=0, beforeClose=0, loadCode=0,
                    unloadCode=0, closeMethod="SC_CLOSE",
                    exitRequested=True, exitOk=True, exitCode=0, remaining=0,
                    errorReport=False, remainingPids=[], monitorPids=[],
                    eventCheck="clear", probeCleanup=True)
    for key, value in expected.items():
        if type(report.get(key)) is not type(value) or report[key] != value:
            raise ValueError(key)
    if not re.fullmatch("[a-f0-9]{32}", run) or report.get("faults") or "timeout" in report:
        raise ValueError("invalid run")
    if not re.fullmatch("[A-Fa-f0-9]{64}", report["probeHash"]):
        raise ValueError("probeHash")
    trial = report["trial"]
    if trial["stage"] != "passed" or trial["h13Bound"] != "12" or trial["partHash"] != part_hash:
        raise ValueError("binding or part digest")
    if {k[4:]:v for k,v in trial.items() if k.startswith("axis")} != AXES:
        raise ValueError("axis profile")
    if trial["h13Hole10"] not in ("48 0.0085 M10 6H 0.02", "48 0.0085 M10 6H 0 end=1",
                                  "48 0.0085 M10 6H 0.02 end=1"):
        raise ValueError("H10")
    if trial["h13Hole11"] not in ("46 0.0085 M10 6H 0.012", "46 0.0085 M10 6H 0.012 end=0"):
        raise ValueError("H11")


def proof(folder):
    if not folder.name.startswith("h13-"):
        raise ValueError("expected native model run")
    raw = (folder / "output.log").read_bytes()
    report = json.loads(raw.decode("utf-8-sig"))
    digest = sha256((folder / "demo.SLDPRT").read_bytes()).hexdigest()
    check(report, folder.name[4:], digest)
    return dict(run=report["runId"], probe=report["probeHash"].lower(), part=digest,
                log=sha256(raw).hexdigest(), scope="model-reopen-only")


if __name__ == "__main__":
    print(json.dumps(proof(Path(sys.argv[1])), indent=2))
