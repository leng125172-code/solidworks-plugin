"""Pin a successful native H13 run for repeated menu tests on the same VM."""
import json
from pathlib import Path
import re
import sys


def source(path):
    report = json.loads(path.read_text(encoding="utf-8-sig"))
    trial = report.get("trial") or {}
    if not (report.get("mode") == "h13" and report.get("revision") == "29.5.1"
            and path.parent.name == "h13-" + report["runId"]
            and report.get("status") == "passed" and report.get("phase") == "done"
            and report.get("probeCleanup") is True and report.get("exitOk") is True
            and (report.get('inputChanged') is False and 'inputPolicy' not in report or
            report.get('inputPolicy') == 'dedicated-win10' and 'inputChanged' not in report) and report.get("remainingPids") == []
            and report.get("monitorPids") == [] and report.get("eventCheck") == "clear"
            and trial.get("stage") == "passed" and trial.get("h13Bound") == "12"
            and re.fullmatch("[0-9a-f]{32}", trial.get("fixtureId", ""))
            and re.fullmatch("[0-9a-f]{64}", trial.get("partHash", ""))):
        raise ValueError("Expected a complete native H13 test")
    return trial["fixtureId"] + "\n" + trial["partHash"] + "\n"


if __name__ == "__main__":
    run = Path(sys.argv[1])
    text = source(run / "output.log")
    (run / "H13.source").write_text(text, encoding="ascii")
