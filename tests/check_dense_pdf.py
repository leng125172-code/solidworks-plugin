"""Compare Poppler word boxes for the six-hole sample, in paper mm."""
from check_overlap_pdf import overlap
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET
import sys


def verify(path, require_clear, axis):
    page, = ET.fromstring(subprocess.check_output(
        ["pdftotext", "-bbox", str(path), "-"])).findall(".//{*}page")
    expected = ["0", "20", "25", "30", "35", "40", "45"]
    boxes = {}
    for word in page.findall(".//{*}word"):
        if word.text not in expected:
            continue
        if word.text in boxes:
            raise ValueError("Duplicate coordinate")
        boxes[word.text] = tuple(float(word.get(k))*25.4/72 for k in
                                 ("xMin", "yMin", "xMax", "yMax"))
    if sorted(boxes, key=lambda v: boxes[v][axis], reverse=axis == 1) != expected:
        raise ValueError(f"Unexpected labels in {path}: {list(boxes)}")
    gaps = [-overlap(boxes[a], boxes[b])[axis] for a, b in zip(expected, expected[1:])]
    print(f"{path}: minimum signed spacing {min(gaps):.3f} mm")
    if require_clear and min(gaps) < .75:
        raise ValueError("PDF coordinate words overlap")
    return boxes


if __name__ == "__main__":
    first, last = [Path(p) for p in sys.argv[1:]]
    axis = int(first.name.startswith("y-"))
    before, after = verify(first, False, axis), verify(last, True, axis)
    if max(abs(a-b) for a, b in zip(before["0"], after["0"])) > .01:
        raise ValueError("Datum moved")
