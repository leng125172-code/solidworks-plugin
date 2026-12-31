"""Verify a native H13 model and, optionally, its separate menu preview."""
import argparse
from hashlib import sha256
import json
from pathlib import Path
import re

AXES = {
    "15_75":"Straight 8>8@20", "45_75":"Straight 10>10@12",
    "75_75":"Straight 8>8@12", "105_75":"Counterbore 13>13@5/7>7@20",
    "15_45":"Counterbore 13>13@5/7>7@20", "45_45":"Countersink 14>7@3.5/7>7@20",
    "75_45":"Stepped 15>15@4/10>10@10/6>6@20", "105_45":"Taper 10>8@20",
    "15_15":"Straight 8>8@20", "45_15":"Straight 8.5>8.5@20",
    "75_15":"Straight 8.5>8.5@16", "105_15":"ConicalShoulder 14>14@4/14>8@7/8>8@14",
}


def _session(report, run, part_hash, mode):
    if not (report.get('inputChanged') is False and 'inputPolicy' not in report or
            report.get('inputPolicy') == 'dedicated-win10' and 'inputChanged' not in report):
        raise ValueError('input policy')
    expected = dict(mode=mode, revision="29.5.1", runId=run, phase="done",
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
    return trial


def check(report, run, part_hash):
    trial = _session(report, run, part_hash, "h13")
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


def right_column(boxes):
    """Read measured solid envelopes, in sheet mm from the lower left of A3."""
    if not isinstance(boxes,str):
        raise ValueError("missing H13 view bounds")
    front,side,axon = [tuple(map(float, row.split(","))) for row in boxes.split("/")]
    for left,bottom,right,top in (front,side,axon):
        if not (0 <= left < right <= 420 and 0 <= bottom < top <= 297):
            raise ValueError("H13 view outside paper")
    if not (side[0] > front[2] and abs(side[1]-front[1]) <= .1 and abs(side[3]-front[3]) <= .1
            and axon[3] < min(148.5,side[1]) and axon[0] > 210
            and axon[0] < side[2] and axon[2] > side[0]):
        raise ValueError("H13 side and axon placement")
    # Factory H13 preview only. An undersized projection must not pass by
    # merely landing in the right quadrant.
    for box,w,h in ((front,120,90),(side,20,90),(axon,140*.4/2**.5,320*.4/6**.5)):
        if abs(box[2]-box[0]-w)>.1 or abs(box[3]-box[1]-h)>.1:
            raise ValueError("H13 view size")


def preview(model, folder, probe):
    source = proof(model)
    if not re.fullmatch(r"h13part-[0-9a-f]{32}", folder.name):
        raise ValueError("expected h13part run")
    raw = (folder / "output.log").read_bytes()
    report = json.loads(raw.decode("utf-8-sig"))
    trial = _session(report, folder.name[8:], source["part"], "h13part")
    if report["probeHash"].lower() != probe.lower() or report["runId"] == source["run"]:
        raise ValueError("preview build or run")
    if trial.get("entryPoint")!="SLDPRT" or trial.get("h13Discard")!="clean":
        raise ValueError("menu preview or discard")
    # Historical diagnostic runs remain readable, but never count as a
    # three-view main sheet. New runs must bind a separate section record.
    if "h13AuxiliaryReopen" in trial or "h13ReopenedSha256" in trial:
        if (trial.get("h13Views")!="3" or trial.get("h13AuxiliaryReopen")!="rear+ABC-17" or
                not isinstance(trial.get("h13ReopenedSha256"),str) or
                not re.fullmatch("[0-9a-f]{64}",trial["h13ReopenedSha256"])):
            raise ValueError("incomplete reopened sections")
    if trial.get("h13Views")=="3":
        if (trial.get("h13Auxiliary")!="rear+ABC-discarded" or
                not isinstance(trial.get("h13AxesSha256"),str) or
                not re.fullmatch("[0-9a-f]{64}",trial.get("h13AxesSha256","")) or
                not re.fullmatch(r"[1-9][0-9]*/1/0",trial.get("h13Dimensions","")) or
                any(not trial.get("h13Section"+k) for k in "ABC")):
            raise ValueError("incomplete independent sections")
    elif trial.get("h13Views")!="7" or "h13Auxiliary" in trial or "h13AxesSha256" in trial:
        raise ValueError("view count")
    right_column(trial.get("h13ViewBoxesMm"))
    if not (type(report.get("monitorsBefore")) is int and report["monitorsBefore"] == 0
            and type(report.get("observationSeconds")) in (int,float) and report["observationSeconds"] >= 10
            and type(report.get("monitorCorePercent")) in (int,float) and 0 <= report["monitorCorePercent"] < 50
            and report.get("detachedAt") and not report.get("recoveredController")):
        raise ValueError("preview exit observation")
    return dict(model=source, run=report["runId"], probe=probe.lower(),
                log=sha256(raw).hexdigest(), scope="SLDPRT-preview-discard-only")


if __name__ == "__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("model",type=Path)
    parser.add_argument("--preview",nargs=2,metavar=("RUN_DIR","PROBE_SHA256"))
    args=parser.parse_args()
    result=preview(args.model,Path(args.preview[0]),args.preview[1]) if args.preview else proof(args.model)
    print(json.dumps(result,indent=2))
