"""Independent check for generated test PDFs using Poppler word boxes."""
import subprocess
import sys
import xml.etree.ElementTree as ET


def words(path):
    xml = subprocess.check_output(["pdftotext", "-bbox", path, "-"])
    root = ET.fromstring(xml)
    pages = root.findall(".//{*}page")
    if len(pages) != 1:
        raise ValueError("Expected one fixture sheet")
    page = pages[0]
    result = {}
    for item in page.findall(".//{*}word"):
        if item.text in ("TEST-THRU", "30", "50", "贯穿", "10"):
            if item.text in result:
                raise ValueError("Ambiguous fixture text")
            result[item.text] = tuple(float(item.get(k))*25.4/72 for k in
                                      ("xMin", "yMin", "xMax", "yMax"))
    return result


def overlap(a, b):
    return tuple(min(a[i+2], b[i+2])-max(a[i], b[i]) for i in range(2))


def check(path, expected):
    data = words(path)
    horizontal, vertical = data["30"], data["50"]
    if horizontal[2]-horizontal[0] <= 0 or vertical[3]-vertical[1] <= 0:
        raise ValueError("Invalid coordinate labels")
    if min(overlap(data["10"], data["贯穿"])) > 0:
        raise ValueError("Unexpected Chinese text overlap")
    dx, dy = overlap(data["TEST-THRU"], horizontal)
    if (min(dx, dy) > 0) != expected:
        raise ValueError(f"Unexpected PDF intersection {dx}, {dy}")
    print(f"PASS {path} signed x/y overlaps in mm: {dx:.3f}, {dy:.3f}")


if __name__ == "__main__":
    if len(sys.argv) != 4:
        raise SystemExit("Supply clear, overlapping and resolved fixture PDFs")
    for path, expected in zip(sys.argv[1:], (False, True, False)):
        check(path, expected)
