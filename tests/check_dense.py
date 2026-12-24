"""Read back the independently checked specimen dimensions and lifecycle."""
import json
import sys
from pathlib import Path
from check_drawing import require


def check(report):
    require(report.get("mode") == "dense" and report["phase"] == "done" and
            report["status"] == "passed" and report["revision"] == "29.5.1", "session")
    for key in ("loaded", "unloaded", "closed", "exitRequested", "exitOk"):
        require(report[key] is True, key)
    for key in ("loadCode", "unloadCode", "remaining", "exitCode"):
        require(type(report[key]) is int and report[key] == 0, key)
    require(report["errorReport"] is False and report["observationSeconds"] >= 10, "monitor")
    t = report["trial"]
    require(t["stage"] == "passed", "stage")
    check_axis(t)
    check_axis({k[2:]: v for k,v in t.items() if k.startswith("y-")})


def check_axis(t):
    require(t["source"] == "unchanged", "original")
    require(t["rowCode"] == "0" and t["spread"] == "adjusted", "adjustment")
    require(t["tightHits"] == "5", "dense negative control")
    datum = float(t["tightPositions"].split(",")[0])
    for name in ("native", "tight", "auto", "final", "reopen"):
        require(t[name+"Values"] == "0,20,25,30,35,40,45", name+" values")
        positions = list(map(float, t[name+"Positions"].split(",")))
        require(len(positions) == 7 and positions[0] == datum, name+" datum")
        if name in ("final", "reopen"):
            require(t[name+"Lines"] == t[name+"Hits"] == "0", name+" interference")
            require(all(b-a >= 5.5 for a,b in zip(positions, positions[1:])), name+" spacing")
    require(t["finalPositions"] == t["reopenPositions"], "persisted anchors")


if __name__ == "__main__":
    check(json.loads(Path(sys.argv[1]).read_text(encoding="utf-8-sig")))
    print("PASS dense drawing")
