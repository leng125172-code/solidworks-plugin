"""Check the generated fixture only. Never open a user drawing."""
import json
import math
import sys
from pathlib import Path


def require(ok, field):
    if not ok:
        raise ValueError(f"Unverified drawing trial: {field}")


def check(report):
    for field in ("loaded", "unloaded", "closed", "exitRequested", "exitOk"):
        require(report.get(field) is True, field)
    for field in ("loadCode", "unloadCode", "exitCode", "remaining"):
        require(type(report.get(field)) is int and report[field] == 0, field)
    require(report.get("errorReport") is False, "errorReport")
    require(report.get("eventCheck")=="clear" and not report.get("faults")
            and report.get("probeCleanup") is True and report.get("monitorPids")==[]
            and report.get("remainingPids")==[], "clean exit")
    cpu=report.get("monitorCorePercent")
    require(type(cpu) in (float,int) and 0<=cpu<50, "monitor CPU")
    require(report.get("observationSeconds", 0) >= 10, "observation")
    for field, expected in {"revision": "29.5.1", "mode": "drawing",
                            "status": "passed", "phase": "done"}.items():
        require(report.get(field) == expected, field)

    trial = report["trial"]
    for field, expected in {
        "stage": "passed", "reload": "0", "views": "2", "dims": "3",
        "valuesMm": "10,50,80", "issues": "0", "movePersisted": "yes",
        "ordinateCode": "0", "verticalCode": "0",
        "clearText": "0", "clearLines": "0", "overlapText": "1", "overlapLines": "1",
        "resolvedText": "0", "resolvedLines": "0", "restoredText": "0", "restoredLines": "0",
        "placement": "Placed", "noRoom": "rolled-back",
        "outsideSheet": "one-callout", "sheetBoundsRestored": "yes",
    }.items():
        require(trial.get(field) == expected, field)
    require(1 <= int(trial["attempts"]) <= 10, "bounded placement")
    require(math.isclose(float(trial["textDeltaMm"]), -5, abs_tol=0.01), "text movement")
    for diameter in (10, 12):
        key = f"half{diameter}"
        gap = float(trial[key + "LineGapMm"])
        require(math.isfinite(gap) and gap > 1, key + " multiline")
        require(trial[key + "OrdinateMm"] == "0,0,30,50", key + " coordinates")
        entries = [trial[f"{key}_{i}"].split() for i in range(1, 6)]
        require(sorted(float(e[1]) for e in entries) == [0, 0, diameter, 30, 50],
                key + " associated values")


if __name__ == "__main__":
    check(json.loads(Path(sys.argv[1]).read_text(encoding="utf-8-sig")))
    print("PASS: lifecycle, visible text movement, 1:2 ordinates and hole update")
