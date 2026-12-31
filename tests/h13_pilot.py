"""Compare the two diagnostic H13 PDF exports. No downloads or release approval."""
import argparse
from collections import Counter
from io import BytesIO
import json
import math
from pathlib import Path
import re
import subprocess

import cairo

from check_mixed import words
from compare_h13 import PDF, bind, check_file, coverage, leader_issues, segments

VARIANT = "H13-pilot-only.pdf"
PILOT = "15,45,7"


def geometry(pdf):
    svg = subprocess.check_output(["pdftocairo", "-svg", pdf, "-"])
    # Native arrow strokes can share a single SVG path with other arrows.
    # Compare individual segments with multiplicity, including hidden rims.
    def read(dashed):
        return Counter(tuple((round(x, 2), round(y, 2)) for x, y in line)
                       for line in segments(BytesIO(svg), dashed=dashed))
    return read(False), read(True)


def pilot_parts(trial, lines):
    """Identify the H05 pilot's shelf, shaft, diameter and arrow triangle."""
    left, bottom, _, _ = map(float, trial["h13ViewBoxesMm"].split("/")[0].split(","))
    centre = left + 15, 297 - bottom - 45

    def unique(candidates):
        candidates = list(candidates)
        if len(candidates) != 1:
            raise ValueError("ambiguous pilot geometry")
        return candidates[0]

    def linked(point):
        for a, b in lines:
            for p, q in ((a, b), (b, a)):
                if math.dist(p, point) < .08:
                    yield q

    tip, elbow = unique((p, q) for a, b in lines for p, q in ((a, b), (b, a))
                        if q[0] < left and abs(math.dist(p, centre) - 3.5) < .28
                        and any(abs(s[1] - q[1]) < .08 and math.dist(s, q) > 5
                                for s in linked(q)))
    shelf = unique(p for p in linked(elbow) if abs(p[1] - elbow[1]) < .08 and p != tip)
    opposite = unique(p for p in linked(tip)
                      if math.dist(p, (2*centre[0]-tip[0], 2*centre[1]-tip[1])) < .28)
    wings = [p for p in linked(tip) if 3 < math.dist(p, tip) < 5]
    if (len(wings) != 2 or not .5 < math.dist(*wings) < 1.5
            or tuple(sorted(wings)) not in lines):
        raise ValueError("ambiguous pilot arrow")
    a, b = wings
    def edge(u, v):
        return tuple(sorted((u, v)))
    return (edge(tip, elbow), edge(elbow, shelf), edge(tip, opposite),
            edge(tip, a), edge(tip, b), edge(a, b))


def pixels(pdf):
    # The vector check does not see filled glyphs, overprints and line weights.
    png = subprocess.check_output(["pdftocairo", "-singlefile", "-png", "-r", "254", pdf, "-"])
    return cairo.ImageSurface.create_from_png(BytesIO(png))


def visual_change(before, after, removed, arrow):
    if before.get_data() == after.get_data():
        return "unchanged"
    if not removed:
        return "unexpected-change"
    # Filled arrowheads do not appear in segments(). Require visible ink
    # to disappear inside the triangle as well as on the long shaft.
    vertices = set(p for edge in arrow for p in edge)
    def lighter(points):
        x, y = (int(10*sum(v)/len(points)) for v in zip(*points))
        def intensity(surface):
            i = y*surface.get_stride()+4*x
            return sum(surface.get_data()[i:i+3])
        return intensity(after) > intensity(before)
    shaft = max(removed, key=lambda line: math.dist(*line))
    if not lighter(vertices) or not lighter(shaft):
        return "unexpected-change"
    # The diagnostic can suppress the shelf and diameter as well. Mask only
    # strokes that actually vanished. 254 dpi equals 10 pixels per mm.
    for surface in (before, after):
        c = cairo.Context(surface)
        c.scale(10, 10)
        c.set_line_width(.6)
        c.set_line_cap(cairo.LINE_CAP_ROUND)
        c.set_source_rgb(1, 1, 1)
        for p, q in removed:
            c.move_to(*p)
            c.line_to(*q)
        c.stroke()
        for p in vertices:
            c.line_to(*p)
        c.fill()
        surface.flush()
    return "pilot-only" if before.get_data() == after.get_data() else "unexpected-change"


def classify(trial, before, after):
    lines, dashed = geometry(before)
    other, hidden = geometry(after)
    if leader_issues(trial, list(lines.elements())):
        raise ValueError("baseline leaders do not match the 13 attached rims")
    if dashed != hidden or other-lines:
        return "unexpected-change"
    labels = words(before)
    if not labels or Counter(labels) != Counter(words(after)):
        return "unexpected-change"
    removed = lines - other
    arrow = ()
    if removed:
        parts = pilot_parts(trial, lines)
        arrow = parts[3:]
        # All three arrow strokes and the shaft must go. A remaining
        # underline or diameter is reported separately in the native log.
        if removed - Counter(parts) or any(part not in removed for part in (parts[0], *parts[3:])):
            return "unexpected-change"
        kept = [r for r in trial["h13CalloutRims"].split("/") if r != PILOT]
        if leader_issues(dict(trial, h13CalloutRims="/".join(kept)), list(other.elements())):
            return "unexpected-change"
    return visual_change(pixels(before), pixels(after), removed, arrow)


def compare(model, run, probe):
    proof, trial = bind(model, run, probe, False)
    if (trial.get("h13Views") != "3" or coverage(trial)
            or PILOT not in trial["h13CalloutRims"].split("/")
            or not re.fullmatch(r"[012]->3 lines=\d+ text=[1-9]\d* issues=\d+", trial.get("h13PilotVisibility", ""))
            or not re.fullmatch(r"\d+->\d+", trial.get("h13PilotCounts", ""))
            or " -> " not in trial.get("h13PilotLines", "")
            or not re.fullmatch("[0-9a-f]{64}", trial.get("h13PilotSha256", ""))):
        raise ValueError("missing paired pilot export or attachment evidence")
    path = run/VARIANT
    check_file(path, dict(trial, h13PreviewSha256=trial["h13PilotSha256"]))
    result = classify(trial, run/PDF, path)
    return dict(run=proof["run"], probe=proof["probe"], log=proof["log"],
                scope="H05-diagnostic-only", outcome=result,
                preview=trial["h13PreviewSha256"], variant=trial["h13PilotSha256"],
                leaderCounts=trial["h13PilotCounts"], visibility=trial["h13PilotVisibility"],
                nativeIssues=trial.get("h13PilotIssues"))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("model", type=Path)
    parser.add_argument("run", type=Path)
    parser.add_argument("probe")
    try:
        report = compare(**vars(parser.parse_args()))
    except (ValueError, OSError, KeyError, TypeError, subprocess.CalledProcessError) as exc:
        parser.error(str(exc))
    print(json.dumps(report, indent=2))
    raise SystemExit(0 if report["outcome"] == "pilot-only" else 1)
